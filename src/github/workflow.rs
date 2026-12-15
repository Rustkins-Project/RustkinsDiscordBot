use anyhow::{Context, Result, ensure};
use serde::{Deserialize, Serialize};
use sqlx::SqliteConnection;
use uuid::Uuid;

use super::{CI, GitHub, enqueue, marker, reconcile, repo_path};
use crate::{
    App, Post,
    discord::text::{sanitize, truncate, units},
    queue::{self, Job},
};

#[derive(Serialize, Deserialize, Debug, Clone, Copy, PartialEq, Eq)]
#[serde(rename_all = "lowercase")]
pub(super) enum Conclusion {
    Failure,
    Success,
    Cancelled,
}

#[derive(Serialize, Deserialize, Debug)]
pub(super) struct Run {
    pub repo_id: i64,
    pub repository: String,
    pub workflow_id: i64,
    pub name: String,
    pub ref_key: String,
    pub ref_label: String,
    pub run_id: i64,
    pub run_number: i64,
    pub attempt: i64,
    pub conclusion: Conclusion,
    pub sha: String,
    pub url: String,
}

#[derive(Serialize, Deserialize)]
struct Notice {
    #[serde(flatten)]
    run: Run,
    jobs: Vec<String>,
}

#[derive(sqlx::FromRow, Default)]
struct Cursor {
    run_number: i64,
    attempt: i64,
    conclusion: Option<String>,
}

impl Cursor {
    fn seen(&self, run: &Run) -> bool {
        (self.run_number, self.attempt) >= (run.run_number, run.attempt)
    }

    fn next(&self, run: &Run) -> Option<&str> {
        match run.conclusion {
            Conclusion::Cancelled => self.conclusion.as_deref(),
            Conclusion::Failure => Some("failure"),
            Conclusion::Success => Some("success"),
        }
    }

    fn transition(&self, run: &Run) -> bool {
        let failed = self.conclusion.as_deref() == Some("failure");
        match run.conclusion {
            Conclusion::Failure => !failed,
            Conclusion::Success => failed,
            Conclusion::Cancelled => false,
        }
    }
}

async fn cursor(db: &mut SqliteConnection, run: &Run) -> Result<Cursor> {
    Ok(sqlx::query_as(
        "SELECT * FROM workflow_cursor WHERE repo_id=? AND workflow_id=? AND ref_key=?",
    )
    .bind(run.repo_id)
    .bind(run.workflow_id)
    .bind(&run.ref_key)
    .fetch_optional(db)
    .await?
    .unwrap_or_default())
}

async fn failed_jobs(github: &GitHub, run: &Run) -> Result<Vec<String>> {
    let path = format!(
        "{}/actions/runs/{}/attempts/{}/jobs",
        repo_path(&run.repository)?,
        run.run_id,
        run.attempt
    );
    github
        .pages(&path, "jobs", 20)
        .await?
        .into_iter()
        .filter(|job| job["conclusion"] == "failure")
        .map(|job| Ok(job["name"].as_str().context("missing job name")?.to_owned()))
        .collect()
}

async fn apply(app: &App, delivery: &Job) -> Result<()> {
    let run: Run = serde_json::from_str(&delivery.payload)?;
    let previous = cursor(&mut *app.db.acquire().await?, &run).await?;
    if previous.seen(&run) {
        return queue::finish(app, delivery, Ok(())).await;
    }
    if previous.transition(&run) {
        let pending = sqlx::query_as(
            "SELECT * FROM queue WHERE name='workflow-notifications'
             AND json_extract(payload,'$.repo_id')=? AND json_extract(payload,'$.workflow_id')=?
             AND json_extract(payload,'$.ref_key')=? AND state IN ('pending','failed')
             AND json_extract(payload,'$.conclusion')<>?",
        )
        .bind(run.repo_id)
        .bind(run.workflow_id)
        .bind(&run.ref_key)
        .bind(previous.next(&run))
        .fetch_all(&app.db)
        .await?;
        reconcile(app, app.cfg.ci_forum, pending).await?;
    }
    let jobs = if run.conclusion == Conclusion::Failure {
        failed_jobs(&app.github, &run).await.unwrap_or_else(|e| {
            tracing::warn!(run_id=run.run_id,attempt=run.attempt,code=%queue::classify(&e).code,
                "GitHub jobs unavailable, alerting without job names");
            Vec::new()
        })
    } else {
        Vec::new()
    };
    let now = app.now();
    let mut tx = app.db.begin_with("BEGIN IMMEDIATE").await?;
    let previous = cursor(&mut tx, &run).await?;
    if !previous.seen(&run) {
        sqlx::query(
            "INSERT INTO workflow_cursor(repo_id,workflow_id,ref_key,run_number,attempt,conclusion)
             VALUES(?,?,?,?,?,?) ON CONFLICT(repo_id,workflow_id,ref_key)
             DO UPDATE SET run_number=excluded.run_number,attempt=excluded.attempt,conclusion=excluded.conclusion"
        ).bind(run.repo_id).bind(run.workflow_id).bind(&run.ref_key).bind(run.run_number)
            .bind(run.attempt).bind(previous.next(&run)).execute(&mut *tx).await?;
        if previous.transition(&run) {
            let unsent = sqlx::query(
                "UPDATE queue SET state='cancelled', completed=? WHERE name='workflow-notifications'
                 AND json_extract(payload,'$.repo_id')=? AND json_extract(payload,'$.workflow_id')=?
                 AND json_extract(payload,'$.ref_key')=? AND state IN ('pending','failed')
                 AND json_extract(payload,'$.conclusion')<>?"
            ).bind(now).bind(run.repo_id).bind(run.workflow_id).bind(&run.ref_key).bind(previous.next(&run))
                .execute(&mut *tx).await?;
            // If the failure never reached Discord, its recovery would be misleading.
            // Likewise a relapse supersedes a recovery that nobody has seen.
            if unsent.rows_affected() == 0 {
                enqueue(
                    &mut tx,
                    CI,
                    &Uuid::new_v4().simple().to_string(),
                    &Notice { run, jobs },
                    now,
                )
                .await?;
            }
        }
    }
    queue::complete(&mut tx, delivery, now).await?;
    tx.commit().await?;
    Ok(())
}

fn post(app: &App, job: &Job) -> Result<Post> {
    let Notice { run, jobs } = serde_json::from_str(&job.payload)?;
    let (title, status) = match run.conclusion {
        Conclusion::Failure => ("🔴 Échec GitHub Actions", "failure"),
        Conclusion::Success => ("🟢 GitHub Actions rétabli", "success"),
        Conclusion::Cancelled => anyhow::bail!("unexpected cancelled notice"),
    };
    let mut content = format!(
        "**{title} · {}**\nWorkflow : {} · {}\nRun #{}, tentative {} · SHA {}\nStatut : {status}\n",
        sanitize(&run.repository, 120),
        sanitize(&run.name, 150),
        sanitize(&run.ref_label, 150),
        run.run_number,
        run.attempt,
        sanitize(truncate(&run.sha, 7), 7)
    );
    let marker = marker(CI, &job.id);
    let footer = format!("{}\n", run.url);
    let reserved = units(&footer) + units(&marker);
    if !jobs.is_empty() {
        content.push_str("Jobs échoués :\n");
        for (index, name) in jobs.iter().enumerate() {
            let line = format!("- {}\n", sanitize(name, 120));
            if units(&content) + units(&line) + reserved + 60 > 1900 {
                content.push_str(&format!("… +{} jobs (voir GitHub)\n", jobs.len() - index));
                break;
            }
            content.push_str(&line);
        }
    }
    ensure!(
        units(&content) + reserved <= 2000,
        "oversize CI notification"
    );
    content.push_str(&footer);
    Ok(Post {
        forum: app.cfg.ci_forum,
        title: format!("GitHub Actions · {} · {}", run.repository, run.name),
        content,
        marker,
        since: job.created,
        ..Post::default()
    })
}

pub async fn workflows(app: &App) -> Result<()> {
    let deliveries = sqlx::query_as::<_,Job>(
        "SELECT * FROM queue WHERE name='workflow-deliveries' AND state='pending' AND due<=?
         ORDER BY due,json_extract(payload,'$.run_number'),json_extract(payload,'$.attempt') LIMIT 20"
    ).bind(app.now()).fetch_all(&app.db).await?;
    for delivery in deliveries {
        if let Err(err) = apply(app, &delivery).await {
            queue::finish(app, &delivery, Err(err)).await?;
        }
    }
    // A newer delivery may be waiting for a retry or the next batch. It can
    // supersede an alert, so decide eligibility before applying the batch limit.
    let notices = sqlx::query_as::<_,Job>(
        "SELECT n.* FROM queue n WHERE n.name='workflow-notifications' AND n.state='pending' AND n.due<=?
         AND NOT EXISTS (
           SELECT 1 FROM queue d WHERE d.name='workflow-deliveries' AND d.state='pending'
           AND json_extract(d.payload,'$.repo_id')=json_extract(n.payload,'$.repo_id')
           AND json_extract(d.payload,'$.workflow_id')=json_extract(n.payload,'$.workflow_id')
           AND json_extract(d.payload,'$.ref_key')=json_extract(n.payload,'$.ref_key')
           AND (json_extract(d.payload,'$.run_number'),json_extract(d.payload,'$.attempt')) >
               (json_extract(n.payload,'$.run_number'),json_extract(n.payload,'$.attempt'))
         ) ORDER BY n.due LIMIT 20"
    ).bind(app.now()).fetch_all(&app.db).await?;
    for job in notices {
        let result = async {
            app.discord.post(post(app, &job)?, None, false).await?;
            Ok(())
        }
        .await;
        queue::finish(app, &job, result).await?;
    }
    Ok(())
}
