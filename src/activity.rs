//! D5. Publish the frozen facts first. Model failures only affect the second queue.
mod facts;
mod ollama;
mod pages;
mod snapshot;
mod source;
#[cfg(test)]
mod tests;

use anyhow::{Context, Result};
use chrono::{DateTime, NaiveDate, NaiveTime};
use serde_json::Value;
use sqlx::types::Json;

use crate::{
    App,
    queue::{self, Job},
};
use ollama::Summary;
pub use ollama::provision;
use snapshot::{Snapshot, Window};

const DIGEST: &str = "activity-digest-publications";
const SUMMARY: &str = "activity-summary-publications";

async fn load_snapshot(app: &App, id: &str) -> Result<Option<Snapshot>> {
    let value: Option<Json<Snapshot>> =
        sqlx::query_scalar("SELECT snapshot FROM activity_snapshots WHERE report_date=?")
            .bind(id)
            .fetch_optional(&app.db)
            .await?;
    Ok(value.map(|row| row.0))
}

async fn freeze(app: &App, id: &str) -> Result<Snapshot> {
    if let Some(snapshot) = load_snapshot(app, id).await? {
        return Ok(snapshot);
    }
    let cfg = &app.cfg;
    let window = Window::new(cfg, id.parse::<NaiveDate>()?)?;
    let cards = source::load(&app.github, &cfg.activity_repo, &cfg.activity_branch).await?;
    let snapshot = window.freeze(cards);
    let insert = sqlx::query(
        "INSERT INTO activity_snapshots(report_date,snapshot) VALUES (?,?) ON CONFLICT(report_date) DO NOTHING"
    ).bind(id).bind(Json(&snapshot)).execute(&app.db).await?;
    if insert.rows_affected() == 1 {
        return Ok(snapshot);
    }
    load_snapshot(app, id)
        .await?
        .context("missing concurrent activity snapshot")
}

async fn load_summary(app: &App, id: &str) -> Result<Option<Summary>> {
    let value: Option<Json<Summary>> =
        sqlx::query_scalar("SELECT summary FROM activity_snapshots WHERE report_date=?")
            .bind(id)
            .fetch_one(&app.db)
            .await?;
    Ok(value.map(|row| row.0))
}

async fn freeze_summary(app: &App, id: &str, snapshot: &Snapshot) -> Result<Summary> {
    if let Some(summary) = load_summary(app, id).await? {
        return Ok(summary);
    }
    let summary = ollama::generate(&app.client, &app.cfg, snapshot).await?;
    let saved = sqlx::query(
        "UPDATE activity_snapshots SET summary=? WHERE report_date=? AND summary IS NULL",
    )
    .bind(Json(&summary))
    .bind(id)
    .execute(&app.db)
    .await?;
    if saved.rows_affected() == 1 {
        return Ok(summary);
    }
    load_summary(app, id)
        .await?
        .context("missing concurrent activity summary")
}

async fn publish(app: &App, job: &Job) -> Result<()> {
    let forum = app.cfg.activity_forum;
    let pages = if job.name == DIGEST {
        freeze(app, &job.id).await?.facts(forum)
    } else {
        let snapshot = load_snapshot(app, &job.id)
            .await?
            .context("missing published activity snapshot")?;
        let summary = freeze_summary(app, &job.id, &snapshot).await?;
        snapshot.report(forum, &summary)
    };
    for page in pages {
        // A crash after Discord accepted a page must update the original starter.
        app.discord.post(page, None, true).await?;
    }
    Ok(())
}

async fn run_due(app: &App, stage: &str, today: &str) -> Result<()> {
    let mut jobs = queue::due(app, stage).await?;
    jobs.sort_by(|a, b| a.id.cmp(&b.id));
    for job in jobs {
        if job.id.as_str() > today {
            continue;
        }
        // Make an interrupted source read or long generation visible to /internal/status.
        let started = sqlx::query(
            "UPDATE queue SET last_attempt=? WHERE name=? AND id=? AND state='pending' AND attempts=?"
        ).bind(app.now()).bind(stage).bind(&job.id).bind(job.attempts).execute(&app.db).await?;
        if started.rows_affected() == 0 {
            continue;
        }
        let outcome = publish(app, &job).await;
        queue::finish(app, &job, outcome).await?;
    }
    Ok(())
}

/// Called at startup and once a minute. Only create today's missing digest.
/// Historical work is resumed from the queue, even before today's due time.
pub async fn cycle(app: &App) -> Result<()> {
    let now = app.now();
    let local = DateTime::from_timestamp_millis(now)
        .context("invalid clock")?
        .with_timezone(&app.cfg.timezone);
    let date = local.date_naive();
    let today = date.to_string();
    // Eligibility is a wall-clock comparison, as in the original worker.
    // During the autumn fold the unique date prevents scheduling twice.
    let scheduled = NaiveTime::from_hms_opt(app.cfg.hour, app.cfg.minute, 0)
        .context("invalid activity time")?;
    if local.time() >= scheduled {
        let mut conn = app.db.acquire().await?;
        queue::enqueue(&mut conn, DIGEST, &today, &Value::Null, now).await?;
    }
    run_due(app, DIGEST, &today).await?;
    if app.cfg.summary_enabled {
        // Also catches the interval between a committed publication and a crash,
        // and reports from days when the model was explicitly switched off.
        sqlx::query(
            "INSERT INTO queue (name,id,payload,created,due)
             SELECT ?, d.id, 'null', ?, ? FROM queue d
             WHERE d.name=? AND d.state='completed' AND d.id <= ?
               AND NOT EXISTS (SELECT 1 FROM queue s WHERE s.name=? AND s.id=d.id)
             ON CONFLICT(name,id) DO NOTHING",
        )
        .bind(SUMMARY)
        .bind(now)
        .bind(now)
        .bind(DIGEST)
        .bind(&today)
        .bind(SUMMARY)
        .execute(&app.db)
        .await?;
        run_due(app, SUMMARY, &today).await?;
    }
    Ok(())
}
