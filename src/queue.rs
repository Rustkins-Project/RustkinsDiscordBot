//! Durable work shares the domain transaction. Workers are single-consumer per queue.
use crate::{App, Failure};
use anyhow::Result;
use serde_json::Value;
use sqlx::SqliteConnection;

pub const NAMES: [&str; 9] = [
    "pull-request-deliveries",
    "pull-request-reminders",
    "question-publications",
    "question-answer-notices",
    "workflow-deliveries",
    "workflow-notifications",
    "infrastructure-notifications",
    "activity-digest-publications",
    "activity-summary-publications",
];

#[derive(Clone, Debug, sqlx::FromRow)]
pub struct Job {
    pub name: String,
    pub id: String,
    pub payload: String,
    pub created: i64,
    pub due: i64,
    pub attempts: i64,
}

pub async fn enqueue(
    db: &mut SqliteConnection,
    name: &str,
    id: &str,
    payload: &Value,
    now: i64,
) -> Result<bool> {
    let result=sqlx::query("INSERT INTO queue(name,id,payload,created,due) VALUES(?,?,?,?,?) ON CONFLICT(name,id) DO NOTHING")
        .bind(name).bind(id).bind(payload.to_string()).bind(now).bind(now).execute(db).await?;
    Ok(result.rows_affected() == 1)
}
pub async fn due(app: &App, name: &str) -> Result<Vec<Job>> {
    Ok(sqlx::query_as("SELECT name,id,payload,created,due,attempts FROM queue WHERE name=? AND state='pending' AND due<=? ORDER BY due,rowid LIMIT 20")
        .bind(name).bind(app.now()).fetch_all(&app.db).await?)
}

pub async fn complete(db: &mut SqliteConnection, job: &Job, now: i64) -> Result<()> {
    let result=sqlx::query("UPDATE queue SET state='completed',completed=?,last_attempt=?,last_error=NULL WHERE name=? AND id=? AND state IN ('pending','failed')")
        .bind(now).bind(now).bind(&job.name).bind(&job.id).execute(&mut *db).await?;
    if result.rows_affected() > 0 {
        sqlx::query("INSERT INTO checkpoints(name,success) VALUES(?,?) ON CONFLICT(name) DO UPDATE SET success=excluded.success")
            .bind(&job.name).bind(now).execute(db).await?;
    }
    Ok(())
}

pub async fn finish(app: &App, job: &Job, outcome: Result<()>) -> Result<()> {
    let now = app.now();
    let Err(err) = outcome else {
        let mut tx = app.db.begin().await?;
        complete(&mut tx, job, now).await?;
        tx.commit().await?;
        return Ok(());
    };
    let failure = classify(&err);
    let attempts = job.attempts + 1;
    let failed =
        !failure.retryable || (attempts >= 5 && job.name != "activity-summary-publications");
    let delay = if job.name.starts_with("activity-") {
        app.cfg.retry_minutes * 60_000
    } else {
        let base = (1i64 << attempts.min(5)).min(30) * 60_000;
        (base as f64 * rand::random::<f64>().mul_add(0.4, 0.8)) as i64
    };
    let next = (now + delay).max(failure.retry_at.unwrap_or(now));
    let result=sqlx::query("UPDATE queue SET attempts=?,last_attempt=?,last_error=?,due=?,state=? WHERE name=? AND id=? AND state='pending' AND attempts=?")
        .bind(attempts).bind(now).bind(&failure.code).bind(next)
        .bind(if failed{"failed"}else{"pending"}).bind(&job.name).bind(&job.id).bind(job.attempts).execute(&app.db).await?;
    if result.rows_affected() > 0 {
        if failed {
            tracing::error!(
                queue = job.name,
                id = job.id,
                attempts,
                code = failure.code,
                "operation failed"
            );
        } else {
            tracing::warn!(
                queue = job.name,
                id = job.id,
                attempts,
                next,
                code = failure.code,
                "retry scheduled"
            );
        }
    }
    Ok(())
}

// Return stable, non-sensitive classifications only. Provider bodies may contain private data.
pub fn classify(err: &anyhow::Error) -> Failure {
    if let Some(f) = err.downcast_ref::<Failure>() {
        return f.clone();
    }
    let (code, retryable) = if let Some(e) = err.downcast_ref::<reqwest::Error>() {
        if let Some(s) = e.status() {
            let n = s.as_u16();
            return Failure {
                code: format!("http_http_{n}"),
                retryable: matches!(n, 408 | 425 | 429 | 500..=599),
                retry_at: None,
            };
        } else if e.is_timeout() {
            ("timeout", true)
        } else if e.is_decode() {
            ("invalid_provider_payload", false)
        } else {
            ("network_error", true)
        }
    } else if err.is::<sqlx::Error>() {
        ("storage_error", true)
    } else if err.is::<std::io::Error>() {
        ("io_error", true)
    } else if err.is::<tokio::time::error::Elapsed>() {
        ("timeout", true)
    } else if err.is::<serde_json::Error>() {
        ("invalid_provider_payload", false)
    } else {
        ("invalid_operation", false)
    };
    Failure {
        code: code.into(),
        retryable,
        retry_at: None,
    }
}

pub async fn requeue(app: &App, name: &str) -> Result<u64> {
    let count=sqlx::query("UPDATE queue SET state='pending',attempts=0,due=?,last_error=NULL WHERE name=? AND state='failed'")
        .bind(app.now()).bind(name).execute(&app.db).await?.rows_affected();
    tracing::warn!(queue = name, count, "requeued failed operations");
    Ok(count)
}

#[derive(serde::Serialize, utoipa::ToSchema)]
#[serde(rename_all = "camelCase")]
pub struct Status {
    pub name: String,
    pub pending: i64,
    pub failed: i64,
    pub oldest_pending_at: Option<String>,
    pub last_succeeded_at: Option<String>,
    pub last_attempted_at: Option<String>,
    pub last_error: Option<String>,
}
fn iso(ms: Option<i64>) -> Option<String> {
    ms.and_then(chrono::DateTime::from_timestamp_millis)
        .map(|d| d.to_rfc3339_opts(chrono::SecondsFormat::Millis, true))
}

pub async fn statuses(app: &App) -> Result<Vec<Status>> {
    let mut list = Vec::new();
    let mut tx = app.db.begin().await?;
    for name in NAMES {
        let (pending, failed, oldest, success): (i64, i64, Option<i64>, Option<i64>) =
            sqlx::query_as(
                "SELECT (SELECT count(*) FROM queue WHERE name=?1 AND state='pending'),
                    (SELECT count(*) FROM queue WHERE name=?1 AND state='failed'),
                    (SELECT min(due) FROM queue WHERE name=?1 AND state='pending'),
                    (SELECT success FROM checkpoints WHERE name=?1)",
            )
            .bind(name)
            .fetch_one(&mut *tx)
            .await?;
        let (last, error) = if name.starts_with("activity-") {
            sqlx::query_as::<_,(Option<i64>,Option<String>)>("SELECT last_attempt,last_error FROM queue WHERE name=? AND last_attempt IS NOT NULL ORDER BY last_attempt DESC LIMIT 1")
                .bind(name).fetch_optional(&mut *tx).await?.unwrap_or_default()
        } else {
            (None, None)
        };
        list.push(Status {
            name: name.into(),
            pending,
            failed,
            oldest_pending_at: iso(oldest),
            // Match the original DateTimeOffset default for queues backed by checkpoints.
            last_succeeded_at: iso(success).or_else(|| {
                (!name.starts_with("activity-")).then(|| "0001-01-01T00:00:00+00:00".to_owned())
            }),
            last_attempted_at: iso(last),
            last_error: error,
        });
    }
    tx.commit().await?;
    Ok(list)
}

#[cfg(test)]
mod tests;
