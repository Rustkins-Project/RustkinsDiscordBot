//! D2: accept a request durably, publish it, and record a single explicit answer.
mod api;
mod messages;
#[cfg(test)]
mod tests;

use crate::{App, Location, queue};
use anyhow::{Result, ensure};
use serde::{Deserialize, Serialize};
use serde_json::Value;
use sha2::{Digest, Sha256};
use sqlx::{FromRow, SqliteConnection};
use uuid::Uuid;

pub use api::router;

const PUBLICATIONS: &str = "question-publications";
const NOTICES: &str = "question-answer-notices";

#[derive(Deserialize, Serialize)]
struct Link {
    label: String,
    url: String,
}

#[derive(Deserialize, Serialize)]
struct Ask {
    idempotency_key: Uuid,
    title: String,
    question: String,
    context: String,
    references: Vec<Link>,
}

#[derive(FromRow)]
struct Question {
    id: String,
    owner: String,
    title: String,
    question: String,
    context: String,
    links: sqlx::types::Json<Vec<Link>>,
    created: i64,
    guild: Option<String>,
    forum: Option<String>,
    thread: Option<String>,
    message: Option<String>,
    answer: Option<String>,
    answer_url: Option<String>,
    author: Option<String>,
    validator: Option<String>,
    validated: Option<i64>,
    publication: String,
}

impl Question {
    fn status(&self) -> &'static str {
        if self.validated.is_some() {
            "answered"
        } else {
            "pending"
        }
    }
    fn location(&self) -> Result<Option<Location>> {
        match (&self.forum, &self.thread, &self.message) {
            (Some(forum), Some(thread), Some(message)) => Ok(Some(Location {
                forum: forum.parse()?,
                thread: thread.parse()?,
                message: message.parse()?,
            })),
            _ => Ok(None),
        }
    }
}

async fn load(
    db: &mut SqliteConnection,
    id: &str,
    owner: Option<&str>,
) -> Result<Option<Question>> {
    Ok(sqlx::query_as(
        "SELECT q.*, CASE WHEN q.thread IS NOT NULL THEN 'published'
                          WHEN j.state = 'failed' THEN 'failed' ELSE 'pending' END AS publication
           FROM questions q LEFT JOIN queue j ON j.name = ? AND j.id = q.id
          WHERE q.id = ? AND (? IS NULL OR q.owner = ?)",
    )
    .bind(PUBLICATIONS)
    .bind(id)
    .bind(owner)
    .bind(owner)
    .fetch_optional(db)
    .await?)
}

// None signals a key already used by this owner with different data.
// Insert first: concurrent submissions serialize on SQLite's write lock before reading.
async fn create(app: &App, owner: &str, input: &Ask) -> Result<Option<Question>> {
    let now = app.now();
    let id = Uuid::new_v4().to_string();
    let key = input.idempotency_key.to_string();
    let hash = Sha256::digest(serde_json::to_vec(input)?).to_vec();
    let mut tx = app.db.begin().await?;
    let inserted = sqlx::query(
        "INSERT INTO questions (id,owner,request_key,request_hash,title,question,context,links,created)
         VALUES (?,?,?,?,?,?,?,?,?) ON CONFLICT(owner,request_key) DO NOTHING"
    ).bind(&id).bind(owner).bind(&key).bind(&hash)
        .bind(input.title.trim()).bind(input.question.trim()).bind(input.context.trim())
        .bind(serde_json::to_string(&input.references)?).bind(now)
        .execute(&mut *tx).await?.rows_affected() == 1;
    let stored_id = if inserted {
        ensure!(
            queue::enqueue(&mut tx, PUBLICATIONS, &id, &Value::Null, now).await?,
            "Duplicate question job"
        );
        id
    } else {
        let (stored_id, previous): (String, Vec<u8>) = sqlx::query_as(
            "SELECT id, request_hash FROM questions WHERE owner = ? AND request_key = ?",
        )
        .bind(owner)
        .bind(&key)
        .fetch_one(&mut *tx)
        .await?;
        if previous != hash {
            return Ok(None);
        }
        stored_id
    };
    let stored = load(&mut tx, &stored_id, Some(owner))
        .await?
        .ok_or_else(|| anyhow::anyhow!("Question missing after insertion"))?;
    tx.commit().await?;
    Ok(Some(stored))
}

pub(crate) struct Selection<'a> {
    pub guild: u64,
    pub thread: u64,
    pub message: u64,
    pub content: &'a str,
    pub author: u64,
    pub validator: u64,
}

pub(crate) async fn answer(app: &App, selection: Selection<'_>) -> Result<bool> {
    let now = app.now();
    let Selection {
        guild,
        thread,
        message,
        content,
        author,
        validator,
    } = selection;
    let authorized = app.cfg.team.iter().any(|(_, id)| *id == validator);
    let valid = authorized
        && guild == app.cfg.guild
        && thread != 0
        && message != 0
        && author != 0
        && !content.trim().is_empty();
    let mut tx = app.db.begin().await?;
    // Freeze the original permalink with the answer even if the forum later moves.
    let id: Option<String> = if valid {
        sqlx::query_scalar(
            "UPDATE questions SET answer = ?, answer_url = ?, author = ?, validator = ?, validated = ?
             WHERE guild = ? AND thread = ? AND validated IS NULL RETURNING id"
        ).bind(content).bind(format!("https://discord.com/channels/{guild}/{thread}/{message}"))
            .bind(author.to_string()).bind(validator.to_string()).bind(now)
            .bind(guild.to_string()).bind(thread.to_string()).fetch_optional(&mut *tx).await?
    } else {
        None
    };
    let (outcome, reference) = if let Some(id) = &id {
        ensure!(
            queue::enqueue(&mut tx, NOTICES, id, &Value::Null, now).await?,
            "Duplicate answer job"
        );
        (
            "accepted",
            format!("question:{}", Uuid::parse_str(id)?.simple()),
        )
    } else {
        ("rejected", format!("thread:{thread}"))
    };
    sqlx::query(
        "INSERT INTO audit (id,occurred,actor,action,outcome,reference)
         VALUES (?, ?, ?, 'question.answer.validate', ?, ?)",
    )
    .bind(Uuid::new_v4().to_string())
    .bind(now)
    .bind(validator.to_string())
    .bind(outcome)
    .bind(reference)
    .execute(&mut *tx)
    .await?;
    tx.commit().await?;
    Ok(id.is_some())
}

async fn publish(app: &App, job: &queue::Job) -> Result<()> {
    let question = {
        let mut db = app.db.acquire().await?;
        load(&mut db, &job.id, None)
            .await?
            .ok_or_else(|| anyhow::anyhow!("Missing question"))?
    };
    let location = messages::send(app, &question).await?;
    let mut tx = app.db.begin().await?;
    sqlx::query("UPDATE questions SET guild = ?, forum = ?, thread = ?, message = ? WHERE id = ?")
        .bind(app.cfg.guild.to_string())
        .bind(location.forum.to_string())
        .bind(location.thread.to_string())
        .bind(location.message.to_string())
        .bind(&job.id)
        .execute(&mut *tx)
        .await?;
    queue::complete(&mut tx, job, app.now()).await?;
    tx.commit().await?;
    Ok(())
}

pub async fn cycle(app: &App) -> Result<()> {
    for name in [PUBLICATIONS, NOTICES] {
        for job in queue::due(app, name).await?.iter().take(20) {
            if let Err(error) = publish(app, job).await {
                queue::finish(app, job, Err(error)).await?;
            }
        }
    }
    Ok(())
}
