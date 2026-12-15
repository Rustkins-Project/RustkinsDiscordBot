use super::*;
use crate::{storage, test_app};
use sqlx::Row;
use std::sync::Arc;
const DAY: i64 = 86_400_000;
async fn fixture() -> App {
    let mut a = test_app().await;
    a.clock = Arc::new(|| 100 * DAY);
    a
}
async fn count(a: &App, table: &str) -> i64 {
    sqlx::query_scalar(&format!("SELECT count(*) FROM {table}"))
        .fetch_one(&a.db)
        .await
        .unwrap()
}
async fn run(a: &App, sql: &str) {
    sqlx::raw_sql(sql).execute(&a.db).await.unwrap();
}
#[tokio::test]
async fn p11_i01_restore_preserves_instants_and_integrity() {
    let mut a = fixture().await;
    let dir = tempfile::tempdir().unwrap();
    let file = dir.path().join("restored.db");
    let file = file.to_str().unwrap();
    run(&a,"INSERT INTO audit VALUES('event',864000001,'actor','validate','accepted','q1');
            INSERT INTO questions VALUES('q1','alice','key',x'00','title','test','ctx','[]',0,'1','2','3','4','réponse exacte','https://discord.com/channels/1/3/5','22','11',864000001);
            INSERT INTO queue VALUES('question-answer-notices','q1','null',0,864000001,'pending',0,NULL,NULL,NULL)").await;
    sqlx::query("VACUUM INTO ?")
        .bind(file)
        .execute(&a.db)
        .await
        .unwrap();
    a.db = storage::open(file, false).await.unwrap();
    storage::migrate(&a.db).await.unwrap();
    assert!(storage::ready(&a.db).await);
    assert_eq!(
        sqlx::query_scalar::<_, String>("PRAGMA integrity_check")
            .fetch_one(&a.db)
            .await
            .unwrap(),
        "ok"
    );
    assert_eq!(
        sqlx::query_scalar::<_, i64>("SELECT occurred FROM audit")
            .fetch_one(&a.db)
            .await
            .unwrap(),
        864000001
    );
    assert_eq!(
        sqlx::query_scalar::<_, String>("SELECT answer FROM questions")
            .fetch_one(&a.db)
            .await
            .unwrap(),
        "réponse exacte"
    );
    assert_eq!(
        crate::queue::due(&a, "question-answer-notices")
            .await
            .unwrap()[0]
            .due,
        864000001
    );
}
#[tokio::test]
async fn p11_i02_multiple_batches_and_strict_boundary() {
    let a = fixture().await;
    run(
        &a,
        "WITH RECURSIVE seq(id) AS (VALUES(0) UNION ALL SELECT id+1 FROM seq WHERE id<1520)
       INSERT INTO audit SELECT id,0,'11','validate','accepted','x' FROM seq;
       INSERT INTO audit VALUES ('today',864000000,'11','validate','accepted','x')",
    )
    .await;
    cycle(&a).await.unwrap();
    assert_eq!(count(&a, "audit").await, 1);
}
const SEED: &str = r#"
    INSERT INTO tracked_pr(repo_id,number,repository,thread_id,message_id,state,created_at,closed_at)
    VALUES(1,1,'acme/repo','100','100','merged',0,0),(1,2,'acme/repo','101','101','closed',0,0);
    INSERT INTO infra_episode VALUES ('runner:acme:5',NULL,2,1,1,2,'test','test');
    INSERT INTO queue(name,id,payload,created,due,state) VALUES
     ('pull-request-reminders','1','{"repo_id":1,"number":1}',0,0,'completed'),
     ('pull-request-deliveries','2','{"repo_id":1,"number":2}',0,0,'pending'),
     ('workflow-deliveries','1','{}',0,0,'completed'),
     ('workflow-notifications','1','{}',0,0,'cancelled'),
     ('infrastructure-notifications','1','{"subject":"runner:acme:5","episode":1}',0,0,'completed'),
     ('infrastructure-notifications','2','{"subject":"runner:acme:5","episode":2}',0,0,'completed');
"#;
#[tokio::test]
async fn p11_i03_preserves_pending_work_and_active_episodes() {
    let a = fixture().await;
    run(&a, SEED).await;
    cycle(&a).await.unwrap();
    assert_eq!(count(&a, "tracked_pr").await, 1);
    assert_eq!(count(&a, "queue").await, 2);
    assert_eq!(count(&a, "queue WHERE id='2'").await, 2);
}
#[tokio::test]
async fn p11_i04_custom_retention() {
    let mut a = fixture().await;
    run(&a, SEED).await;
    Arc::make_mut(&mut a.cfg).retention_days = [110; 5];
    cycle(&a).await.unwrap();
    assert_eq!(count(&a, "tracked_pr").await, 2);
    assert_eq!(count(&a, "queue").await, 6);
}
#[tokio::test]
async fn p11_i05_partial_delete_rolls_back() {
    let a = fixture().await;
    run(&a, SEED).await;
    run(
        &a,
        "CREATE TRIGGER broken AFTER DELETE ON queue WHEN OLD.name='pull-request-reminders'
        BEGIN SELECT RAISE(ABORT, 'failure'); END",
    )
    .await;
    assert!(cycle(&a).await.is_err());
    assert_eq!(count(&a, "tracked_pr").await, 2);
    assert_eq!(count(&a, "queue").await, 6);
}
#[tokio::test]
async fn p11_i06_questions_opt_in_recent_and_pending() {
    let mut a = fixture().await;
    run(&a,"INSERT INTO questions(id,owner,request_key,request_hash,title,question,context,links,created)
        VALUES('a','alice','1',x'00','t','q','c','[]',0),('b','alice','2',x'00','t','q','c','[]',0),('c','alice','3',x'00','t','q','c','[]',0);
        UPDATE questions SET guild='1',forum='2',thread='3',message='4',answer='yes',answer_url='url',author='11',validator='22',validated=8640000000 WHERE id='c';
        INSERT INTO queue(name,id,payload,created,due,state) VALUES
        ('question-publications','a','null',0,0,'completed'),('question-answer-notices','b','null',0,0,'pending')").await;
    cycle(&a).await.unwrap();
    assert_eq!(count(&a, "questions").await, 3);
    Arc::make_mut(&mut a.cfg).retention_days[4] = 1;
    cycle(&a).await.unwrap();
    assert_eq!(count(&a, "questions").await, 2);
    assert_eq!(count(&a, "queue").await, 1);
    run(&a, "UPDATE queue SET state='completed'").await;
    cycle(&a).await.unwrap();
    assert_eq!(count(&a, "questions WHERE id='c'").await, 1);
    assert_eq!(count(&a, "queue").await, 0);
}
#[tokio::test]
async fn p11_i07_indexed_cutoffs() {
    let a = fixture().await;
    for (sql, index) in [
        (CLOSED, "tracked_pr_closed"),
        (DELIVERIES, "queue_created"),
        (NOTICES, "queue_created"),
        (AUDIT, "audit_occurred"),
        (QUESTIONS, "questions_created"),
    ] {
        let plan = sqlx::query(&format!("EXPLAIN QUERY PLAN {sql}"))
            .bind(1)
            .fetch_all(&a.db)
            .await
            .unwrap();
        let lines = plan
            .iter()
            .map(|r| r.get::<String, _>(3))
            .collect::<Vec<_>>();
        assert!(lines.iter().any(|d| d.contains(index)), "{lines:?}");
    }
}
#[tokio::test]
async fn p11_i08_injected_clock_and_pr_state_roundtrip() {
    let a = fixture().await;
    for (n, state) in ["open", "draft", "closed", "merged", "unknown"]
        .iter()
        .enumerate()
    {
        let result=sqlx::query("INSERT INTO tracked_pr(repo_id,number,repository,thread_id,message_id,state,created_at) VALUES(1,?,'repo','1','1',?,0)").bind(n as i64).bind(state).execute(&a.db).await;
        assert_eq!(result.is_err(), *state == "unknown");
        if result.is_ok() {
            assert_eq!(
                sqlx::query_scalar::<_, String>("SELECT state FROM tracked_pr WHERE number=?")
                    .bind(n as i64)
                    .fetch_one(&a.db)
                    .await
                    .unwrap(),
                *state
            );
        }
    }
    cycle(&a).await.unwrap();
    assert_eq!(count(&a, "tracked_pr WHERE closed_at=8640000000").await, 2);
}
