use super::*;
use crate::{storage, test_app};
use std::sync::Arc;
fn failure(code: &str, retryable: bool, retry_at: Option<i64>) -> anyhow::Error {
    Failure {
        code: code.into(),
        retryable,
        retry_at,
    }
    .into()
}
async fn job(app: &App, name: &str) -> Job {
    let mut db = app.db.acquire().await.unwrap();
    enqueue(&mut db, name, "id", &Value::Null, app.now())
        .await
        .unwrap();
    drop(db);
    due(app, name).await.unwrap().pop().unwrap()
}
#[tokio::test]
async fn p02_i01_permanent_error_is_immediate() {
    let a = test_app().await;
    finish(
        &a,
        &job(&a, NAMES[0]).await,
        Err(failure("discord_http_403", false, None)),
    )
    .await
    .unwrap();
    assert_eq!(statuses(&a).await.unwrap()[0].failed, 1);
}
#[tokio::test]
async fn p02_i02_fifth_failure_ends_retry() {
    let mut a = test_app().await;
    for i in 1..=5 {
        a.clock = Arc::new(move || i * 3_600_000);
        let j = job(&a, NAMES[0]).await;
        assert_eq!(j.attempts, i - 1);
        finish(&a, &j, Err(failure("timeout", true, None)))
            .await
            .unwrap();
        let status = statuses(&a).await.unwrap();
        assert_eq!(status[0].failed, i64::from(i == 5));
        assert_eq!(status[0].pending, i64::from(i < 5));
    }
}
#[tokio::test]
async fn p02_i03_every_queue_has_independent_replay() {
    let a = test_app().await;
    for name in NAMES {
        finish(&a, &job(&a, name).await, Err(anyhow::anyhow!("sensitive")))
            .await
            .unwrap();
    }
    let statuses = statuses(&a).await.unwrap();
    for status in statuses {
        assert_eq!(status.failed, 1);
        assert!(!status.last_error.unwrap_or_default().contains("sensitive"));
        assert_eq!(requeue(&a, &status.name).await.unwrap(), 1);
        assert_eq!(requeue(&a, &status.name).await.unwrap(), 0);
        assert_eq!(due(&a, &status.name).await.unwrap()[0].attempts, 0);
    }
}
#[tokio::test]
async fn p02_i04_checkpoint_survives_history_purge() {
    let a = test_app().await;
    finish(&a, &job(&a, NAMES[0]).await, Ok(())).await.unwrap();
    sqlx::query("DELETE FROM queue")
        .execute(&a.db)
        .await
        .unwrap();
    assert!(statuses(&a).await.unwrap()[0].last_succeeded_at.is_some());
}
#[tokio::test]
async fn p02_i05_respects_provider_deadline() {
    let a = test_app().await;
    let next = a.now() + 90_000_000;
    finish(
        &a,
        &job(&a, NAMES[1]).await,
        Err(failure("github_http_429", true, Some(next))),
    )
    .await
    .unwrap();
    assert!(due(&a, NAMES[1]).await.unwrap().is_empty());
    assert_eq!(
        statuses(&a).await.unwrap()[1].oldest_pending_at,
        iso(Some(next))
    );
}
#[tokio::test]
async fn p02_i06_millisecond_deadlines_survive_restart_and_migration() {
    let dir = tempfile::tempdir().unwrap();
    let file = dir.path().join("test.db");
    let file = file.to_str().unwrap();
    let mut a = test_app().await;
    a.clock = Arc::new(|| 1_700_000_000_123);
    a.db = storage::open(file, true).await.unwrap();
    storage::migrate(&a.db).await.unwrap();
    let before = job(&a, NAMES[0]).await;
    a.db.close().await;
    a.db = storage::open(file, false).await.unwrap();
    storage::migrate(&a.db).await.unwrap();
    assert_eq!(due(&a, NAMES[0]).await.unwrap()[0].due, before.due);
}
#[tokio::test]
async fn p02_i07_due_ordered_and_bounded() {
    let a = test_app().await;
    let mut db = a.db.acquire().await.unwrap();
    for i in (0..30).rev() {
        enqueue(&mut db, NAMES[0], &i.to_string(), &Value::Null, i)
            .await
            .unwrap();
    }
    drop(db);
    let batch = due(&a, NAMES[0]).await.unwrap();
    assert_eq!(batch.len(), 20);
    for (i, j) in batch.iter().enumerate() {
        assert_eq!(j.id, i.to_string())
    }
}
#[tokio::test]
async fn p02_i08_composite_index() {
    let a = test_app().await;
    let plan=sqlx::query("EXPLAIN QUERY PLAN SELECT * FROM queue WHERE name=? AND state='pending' AND due<=? ORDER BY due,rowid LIMIT 20")
        .bind(NAMES[0]).bind(a.now()).fetch_one(&a.db).await.unwrap();
    assert!(sqlx::Row::get::<String, _>(&plan, 3).contains("queue_due"));
}
#[test]
fn p02_u14_forbidden_is_permanent() {
    assert!(!classify(&failure("discord_http_403", false, None)).retryable)
}
#[test]
fn p02_u15_provider_retry_date_preserved() {
    assert_eq!(
        classify(&failure("github_http_429", true, Some(12))).retry_at,
        Some(12)
    )
}
#[test]
fn p02_u16_quota_forbidden_is_retryable() {
    assert!(classify(&failure("github_http_403", true, None)).retryable)
}
#[tokio::test]
async fn p02_u17_network_failure() {
    let error = reqwest::Client::builder()
        .no_proxy()
        .build()
        .unwrap()
        .get("http://127.0.0.1:0")
        .send()
        .await
        .unwrap_err();
    let failure = classify(&error.into());
    assert_eq!(failure.code, "network_error");
    assert!(failure.retryable)
}
