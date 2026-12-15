use super::*;
use crate::{discord::fixtures::*, github::workflow::Conclusion};

#[tokio::test]
async fn p01_u04_workflow_values() {
    for value in ["failure", "success", "cancelled"] {
        let parsed: Conclusion = serde_json::from_value(json!(value)).unwrap();
        assert_eq!(serde_json::to_value(parsed).unwrap(), value);
    }
    assert!(serde_json::from_value::<Conclusion>(json!("unknown")).is_err());
    let app = crate::test_app().await;
    for state in ["open", "draft", "closed", "merged", "unknown"] {
        let saved=sqlx::query_scalar::<_,String>(
            "INSERT OR REPLACE INTO tracked_pr(repo_id,repository,number,thread_id,message_id,state,created_at)
             VALUES(42,'acme/repo',7,'40','41',?,?) RETURNING state")
            .bind(state).bind(START).fetch_one(&app.db).await;
        if state == "unknown" {
            assert!(
                saved
                    .unwrap_err()
                    .as_database_error()
                    .unwrap()
                    .is_check_violation()
            );
        } else {
            assert_eq!(saved.unwrap(), state);
        }
    }
}

async fn step(app: &App, number: i64, attempt: i64, conclusion: &str) {
    assert_eq!(
        send(app, "workflow_run", &run(number, attempt, conclusion)).await,
        202
    );
    workflows(app).await.unwrap();
}

#[tokio::test]
async fn p07_i01_attempt_jobs_paginate_p07_u09_delivery_and_notice_complete() {
    let (app, api, forum) = fixture().await;
    let mut first = vec![json!({"conclusion":"success"}); 99];
    first.push(json!({"name":"build","conclusion":"failure"}));
    for (page, jobs) in [
        ("1", first),
        ("2", vec![json!({"name":"test","conclusion":"failure"})]),
    ] {
        Mock::given(method("GET"))
            .and(path("/repos/acme/repo/actions/runs/101/attempts/2/jobs"))
            .and(query_param("page", page))
            .respond_with(
                ResponseTemplate::new(200).set_body_json(json!({"total_count":101,"jobs":jobs})),
            )
            .expect(1)
            .mount(&api)
            .await;
    }
    step(&app, 1, 2, "failure").await;
    assert_eq!(api.received_requests().await.unwrap().len(), 2);
    assert_eq!(queue_count(&app, RUNS, "completed").await, 1);
    assert_eq!(queue_count(&app, CI, "completed").await, 1);
    let posts = forum.posts();
    assert_eq!(posts.len(), 1);
    assert!(posts[0].content.contains("- build\n- test"));
    assert!(posts[0].content.contains("tentative 2 · SHA abc1234"));
}

#[tokio::test]
async fn p07_i02_reconcile_failure_and_recovery_before_opposite_transition() {
    let (app, _api, forum) = fixture().await;
    for (number, state) in [(1, "failure"), (2, "success"), (3, "failure")] {
        forum.lose_ack();
        step(&app, number, 1, state).await;
        assert_eq!(queue_count(&app, CI, "completed").await, number - 1);
        assert_eq!(queue_count(&app, CI, "pending").await, 1);
    }
    assert_eq!(forum.posts().len(), 3);
}

#[tokio::test]
async fn p07_i03_first_failure_and_recovery_p07_i04_skip_obsolete_job_lookups() {
    let (app, api, forum) = fixture().await;
    step(&app, 1, 1, "success").await;
    assert!(forum.posts().is_empty());
    step(&app, 2, 2, "failure").await;
    step(&app, 2, 2, "failure").await;
    step(&app, 2, 1, "success").await;
    step(&app, 1, 3, "failure").await;
    assert_eq!(api.received_requests().await.unwrap().len(), 1);
    assert_eq!(forum.posts().len(), 1);
    assert!(!forum.posts()[0].content.contains("Jobs échoués"));
    step(&app, 3, 1, "failure").await;
    step(&app, 3, 2, "cancelled").await;
    step(&app, 3, 3, "success").await;
    step(&app, 4, 1, "success").await;
    assert_eq!(forum.posts().len(), 2);
    assert!(forum.posts()[1].content.contains("rétabli"));
}

#[tokio::test]
async fn p07_i05_newer_pending_success_holds_notice_p07_i06_unsent_and_cancelled_do_not_recover() {
    let (mut app, _api, forum) = fixture().await;
    for (n, result) in [(1, "failure"), (2, "cancelled"), (3, "success")] {
        assert_eq!(send(&app, "workflow_run", &run(n, 1, result)).await, 202);
    }
    sqlx::query("UPDATE queue SET due=due+1000 WHERE json_extract(payload,'$.run_number')=3")
        .execute(&app.db)
        .await
        .unwrap();
    workflows(&app).await.unwrap();
    assert_eq!(queue_count(&app, CI, "pending").await, 1);
    assert!(forum.posts().is_empty());
    advance(&mut app, 1000);
    workflows(&app).await.unwrap();
    assert_eq!(queue_count(&app, CI, "cancelled").await, 1);
    assert!(forum.posts().is_empty());
}

#[tokio::test]
async fn p07_u07_serenity_one_post_p07_u08_jobs_truncated_keep_link_and_marker() {
    let (mut app, api, _) = fixture().await;
    let (adapter, server) = discord().await;
    app.discord = adapter;
    let jobs = (0..60)
        .map(|id| json!({"name":format!("job-{id}-{}","🎲".repeat(90)),"conclusion":"failure"}))
        .collect::<Vec<_>>();
    endpoint(
        &api,
        "/repos/acme/repo/actions/runs/101/attempts/1/jobs",
        json!({"total_count":60,"jobs":jobs}),
    )
    .await;
    identity(&server).await;
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[]}),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/103/threads/archived/public",
        json!({"threads":[]}),
    )
    .await;
    respond(
        &server,
        "POST",
        "channels/103/threads",
        json!({"id":"50","message":{"id":"50"}}),
    )
    .await;
    step(&app, 1, 1, "failure").await;
    let requests = server.received_requests().await.unwrap();
    let payload: Value = requests.last().unwrap().body_json().unwrap();
    let text = payload["message"]["content"].as_str().unwrap();
    let id: String = sqlx::query_scalar("SELECT id FROM queue WHERE name=?")
        .bind(CI)
        .fetch_one(&app.db)
        .await
        .unwrap();
    let marker = format!("[rustkins-ci:{id}]");
    assert!(text.contains("job-0-") && text.contains("jobs (voir GitHub)"));
    assert!(text.contains("https://github.com/acme/repo/actions/runs/101"));
    assert!(text.ends_with(&marker));
    assert!(text.encode_utf16().count() <= 2000);
    server.reset().await;
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[thread(50,103,&marker,false)]}),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/50/messages/50",
        message(50, 99, &marker),
    )
    .await;
    sqlx::query("UPDATE queue SET state='pending' WHERE name=?")
        .bind(CI)
        .execute(&app.db)
        .await
        .unwrap();
    workflows(&app).await.unwrap();
    assert_eq!(queue_count(&app, CI, "completed").await, 1);
    assert!(
        server
            .received_requests()
            .await
            .unwrap()
            .iter()
            .all(|r| r.method == "GET")
    );
}

#[tokio::test]
async fn p07_u10_invalid_delivery_and_independent_forbidden_notice_do_not_stop_the_cycle() {
    let (app, _api, forum) = fixture().await;
    queue::enqueue(
        &mut app.db.acquire().await.unwrap(),
        RUNS,
        "broken",
        &json!({}),
        START,
    )
    .await
    .unwrap();
    forum.reject("discord_http_403", false);
    step(&app, 1, 1, "failure").await;
    assert_eq!(queue_count(&app, RUNS, "failed").await, 1);
    assert_eq!(queue_count(&app, RUNS, "completed").await, 1);
    assert_eq!(queue_count(&app, CI, "failed").await, 1);
}
