//! Expiration is bounded per statement. A failed batch rolls back including its triggers.
use crate::App;
use anyhow::Result;

const CLOSED: &str = "DELETE FROM tracked_pr WHERE rowid IN (
    SELECT p.rowid FROM tracked_pr p WHERE p.closed_at<? AND p.state IN ('closed','merged')
    AND NOT EXISTS (
      SELECT 1 FROM queue q WHERE q.name='pull-request-deliveries' AND q.state='pending'
        AND json_extract(q.payload,'$.repo_id')=p.repo_id
        AND json_extract(q.payload,'$.number')=p.number
    ) LIMIT 500)";
const DELIVERIES: &str = "DELETE FROM queue WHERE rowid IN (
    SELECT rowid FROM queue WHERE name IN ('pull-request-deliveries','workflow-deliveries')
    AND state<>'pending' AND created<? LIMIT 500)";
const NOTICES:&str="DELETE FROM queue WHERE rowid IN (
    SELECT q.rowid FROM queue q WHERE q.name IN ('workflow-notifications','infrastructure-notifications')
    AND q.state IN ('completed','cancelled') AND q.created<?
    AND (q.name='workflow-notifications' OR NOT EXISTS (
      SELECT 1 FROM infra_episode e WHERE e.subject=json_extract(q.payload,'$.subject')
      AND e.episode=json_extract(q.payload,'$.episode') AND e.active=1
    )) LIMIT 500)";
const AUDIT: &str = "DELETE FROM audit WHERE rowid IN (
    SELECT rowid FROM audit WHERE occurred<? LIMIT 500)";
const QUESTIONS: &str = "DELETE FROM questions WHERE rowid IN (
    SELECT q.rowid FROM questions q WHERE q.created<?1 AND (q.validated IS NULL OR q.validated<?1)
    AND NOT EXISTS (
      SELECT 1 FROM queue w WHERE w.name IN ('question-publications','question-answer-notices')
      AND w.id=q.id AND w.state='pending'
    ) LIMIT 500)";
pub async fn cycle(app: &App) -> Result<()> {
    let now = app.now();
    sqlx::query("UPDATE tracked_pr SET closed_at=? WHERE state IN ('closed','merged') AND closed_at IS NULL")
        .bind(now).execute(&app.db).await?;
    for (days, statement) in app
        .cfg
        .retention_days
        .into_iter()
        .zip([CLOSED, DELIVERIES, NOTICES, AUDIT, QUESTIONS])
    {
        if days == 0 {
            continue;
        }
        let before = now - days * 86_400_000;
        while sqlx::query(statement)
            .bind(before)
            .execute(&app.db)
            .await?
            .rows_affected()
            == 500
        {}
    }
    Ok(())
}

#[cfg(test)]
mod tests;
