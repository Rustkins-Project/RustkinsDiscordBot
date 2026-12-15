use super::*;
use crate::discord::fixtures::*;
use std::time::Duration;

const PR: &str = "/repos/acme/repo/pulls/7";
const REVIEWS: &str = "/repos/acme/repo/pulls/7/reviews";
const CHECKS: &str = "/repos/acme/repo/commits/abc/check-runs";
const MARK: &str = "[rustkins-pr:42:7]";

fn data() -> Value {
    json!({
        "base":{"repo":{"id":42},"ref":"main"},"head":{"sha":"abc","ref":"feature"},
        "merged":false,"state":"open","draft":false,
        "requested_reviewers":[{"login":"ALICE"},{"login":"unknown"}],
        "requested_teams":[{"slug":"backend"}],
        "title":"**bold** @everyone","user":{"login":"alice"},
        "body":"[click](https://example.com) [rustkins-pr:42:8]",
        "html_url":"https://github.com/acme/repo/pull/7",
        "created_at":"2025-01-01T00:00:00Z","comments":3,"review_comments":2
    })
}

async fn github(server: &MockServer, pr: Value) {
    server.reset().await;
    endpoint(server, PR, pr).await;
    endpoint(server, REVIEWS, json!([])).await;
    endpoint(server, CHECKS, json!({"total_count":0,"check_runs":[]})).await;
}

async fn deliver(app: &App) {
    assert_eq!(
        send(
            app,
            "pull_request",
            &json!({
                "repository":{"id":42,"full_name":"acme/repo"},"pull_request":{"number":7}
            })
        )
        .await,
        202
    );
    pull_requests(app).await.unwrap();
}

#[tokio::test]
async fn p06_i01_checks_paginate_and_votes_use_last_decisive_review() {
    let (app, api, forum) = fixture().await;
    endpoint(&api, PR, data()).await;
    endpoint(
        &api,
        REVIEWS,
        json!([
            {"user":{"login":"alice"},"state":"APPROVED","submitted_at":"2025-01-01"},
            {"user":{"login":"Alice"},"state":"DISMISSED","submitted_at":"2025-01-02"},
            {"user":{"login":"bob"},"state":"CHANGES_REQUESTED","submitted_at":"2025-01-01"},
            {"user":{"login":"bob"},"state":"COMMENTED","submitted_at":"2025-01-02"},
            {"user":{"login":"carol"},"state":"APPROVED","submitted_at":"2025-01-03"}
        ]),
    )
    .await;
    for (page, checks) in [
        ("1", vec![json!({"status":"in_progress"}); 100]),
        (
            "2",
            vec![json!({"status":"completed","conclusion":"timed_out"})],
        ),
    ] {
        Mock::given(path(CHECKS))
            .and(query_param("page", page))
            .respond_with(
                ResponseTemplate::new(200)
                    .set_body_json(json!({"total_count":101,"check_runs":checks})),
            )
            .expect(1)
            .mount(&api)
            .await;
    }
    deliver(&app).await;
    let message = &forum.posts()[0].content;
    assert!(message.contains("Checks : failed · Commentaires : 5 · Événements de review : 5"));
    assert!(message.contains("Approbations : carol · Changements demandés : bob"));
}

#[tokio::test]
async fn p06_i02_history_limit_checks_the_2001st_item() {
    let (app, api, forum) = fixture().await;
    endpoint(&api, PR, data()).await;
    Mock::given(path(REVIEWS))
        .and(query_param("per_page", "100"))
        .respond_with(ResponseTemplate::new(200).set_body_json(vec![json!({}); 100]))
        .expect(20)
        .mount(&api)
        .await;
    Mock::given(path(REVIEWS))
        .and(query_param("per_page", "1"))
        .and(query_param("page", "2001"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!([{"id":2001}])))
        .expect(1)
        .mount(&api)
        .await;
    deliver(&app).await;
    assert_eq!(queue_count(&app, DELIVERIES, "failed").await, 1);
    assert!(forum.posts().is_empty());
}

#[tokio::test]
async fn p06_i04_recheck_at_send_and_retry_p06_u17_worker_completes_both_queues() {
    let (mut app, api, forum) = fixture().await;
    github(&api, data()).await;
    deliver(&app).await;
    advance(&mut app, 48 * HOUR - 1);
    pull_requests(&app).await.unwrap();
    assert_eq!(forum.posts().len(), 1);
    advance(&mut app, 1);
    forum.reject("timeout", true);
    pull_requests(&app).await.unwrap();
    assert_eq!(queue_count(&app, REMINDERS, "pending").await, 1);
    advance(&mut app, 3 * 60_000);
    pull_requests(&app).await.unwrap();
    assert_eq!(forum.posts()[1].marker, "[rustkins-pr-reminder:42:7:1]");
    assert_eq!(forum.posts()[1].mentions, [11]);
    assert_eq!(queue_count(&app, DELIVERIES, "completed").await, 1);
    assert_eq!(queue_count(&app, REMINDERS, "completed").await, 1);
    advance(&mut app, 48 * HOUR - 3 * 60_000);
    forum.reject("timeout", true);
    pull_requests(&app).await.unwrap();
    let mut pr = data();
    pr["requested_reviewers"] = json!([]);
    pr["requested_teams"] = json!([]);
    github(&api, pr).await;
    advance(&mut app, 3 * 60_000);
    pull_requests(&app).await.unwrap();
    assert_eq!(queue_count(&app, REMINDERS, "completed").await, 2);
    assert_eq!(forum.posts().len(), 2);
}

#[tokio::test]
async fn p06_i05_team_review_p06_i06_sync_preserves_counters_and_first_closure() {
    let (mut app, api, forum) = fixture().await;
    let mut pr = data();
    pr["draft"] = json!(true);
    pr["requested_reviewers"] = json!([]);
    github(&api, pr.clone()).await;
    advance(&mut app, 48 * HOUR);
    deliver(&app).await;
    assert_eq!(forum.posts().len(), 1);
    pr["draft"] = json!(false);
    github(&api, pr.clone()).await;
    deliver(&app).await;
    assert_eq!(forum.posts().len(), 2);
    assert!(forum.posts()[1].content.contains("Équipes : backend"));
    assert!(forum.posts()[1].mentions.is_empty());
    pr["title"] = json!("v2");
    github(&api, pr.clone()).await;
    deliver(&app).await;
    assert!(forum.posts()[0].title.ends_with("v2"));
    assert_eq!(forum.posts().len(), 2);
    pr["state"] = json!("closed");
    github(&api, pr.clone()).await;
    deliver(&app).await;
    let closed = app.now();
    advance(&mut app, 49 * HOUR);
    deliver(&app).await;
    let row: (i64, i64, String) =
        sqlx::query_as("SELECT reminders,closed_at,thread_id FROM tracked_pr")
            .fetch_one(&app.db)
            .await
            .unwrap();
    assert_eq!(row, (1, closed, u64::MAX.to_string()));
    pr["state"] = json!("open");
    github(&api, pr).await;
    deliver(&app).await;
    assert_eq!(forum.posts()[2].marker, "[rustkins-pr-reminder:42:7:2]");
    assert_eq!(
        sqlx::query_scalar::<_, Option<i64>>("SELECT closed_at FROM tracked_pr")
            .fetch_one(&app.db)
            .await
            .unwrap(),
        None
    );
    advance(&mut app, 48 * HOUR);
    pull_requests(&app).await.unwrap();
    assert_eq!(forum.posts().len(), 3);
}

async fn tracked() -> (App, MockServer, MockServer) {
    let (mut app, api, _) = fixture().await;
    let (adapter, server) = discord().await;
    app.discord = adapter;
    github(&api, data()).await;
    sqlx::query(
        "INSERT INTO tracked_pr(repo_id,repository,number,thread_id,message_id,state,created_at)
        VALUES(42,'acme/repo',7,'40','41','open',?)",
    )
    .bind(START)
    .execute(&app.db)
    .await
    .unwrap();
    (app, api, server)
}

#[tokio::test]
async fn p06_u07_deleted_reference_reconciles_then_edits() {
    let (app, _api, server) = tracked().await;
    failure(&server, "GET", "channels/40", 404, 10003).await;
    identity(&server).await;
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[thread(50,101,MARK,false)]}),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/50/messages/50",
        message(51, 99, MARK),
    )
    .await;
    respond(&server, "GET", "channels/50", thread(50, 101, MARK, false)).await;
    respond(&server, "PATCH", "channels/50/messages/51", json!({})).await;
    deliver(&app).await;
    assert_eq!(
        sqlx::query_scalar::<_, String>("SELECT thread_id FROM tracked_pr")
            .fetch_one(&app.db)
            .await
            .unwrap(),
        "50"
    );
}

#[tokio::test]
async fn p06_u08_edits_archived_reference_without_history() {
    let (app, _api, server) = tracked().await;
    respond(&server, "GET", "channels/40", thread(40, 101, MARK, true)).await;
    respond(&server, "PATCH", "channels/40", json!({})).await;
    respond(&server, "PATCH", "channels/40/messages/41", json!({})).await;
    deliver(&app).await;
    assert_eq!(server.received_requests().await.unwrap().len(), 3);
    assert_eq!(queue_count(&app, DELIVERIES, "completed").await, 1);
}

#[tokio::test]
async fn p06_u09_existing_reminder_marker_prevents_duplicate() {
    let (mut app, _api, server) = tracked().await;
    advance(&mut app, 48 * HOUR);
    let marker = "[rustkins-pr-reminder:42:7:1]";
    identity(&server).await;
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[thread(50,101,marker,false)]}),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/50/messages/50",
        message(50, 99, marker),
    )
    .await;
    pull_requests(&app).await.unwrap();
    assert_eq!(queue_count(&app, REMINDERS, "completed").await, 1);
    assert_eq!(server.received_requests().await.unwrap().len(), 3);
}

#[tokio::test]
async fn p06_u10_forbidden_p06_u12_limited_and_cancelled_never_recreate() {
    for status in [403, 429] {
        let (app, _api, server) = tracked().await;
        failure(&server, "GET", "channels/40", status, 50013).await;
        deliver(&app).await;
        assert_eq!(
            queue_count(
                &app,
                DELIVERIES,
                if status == 403 { "failed" } else { "pending" }
            )
            .await,
            1
        );
        assert_eq!(server.received_requests().await.unwrap().len(), 1);
    }
    let (app, _api, server) = tracked().await;
    route("GET", "channels/40")
        .respond_with(ResponseTemplate::new(200).set_delay(Duration::from_secs(5)))
        .mount(&server)
        .await;
    assert!(
        tokio::time::timeout(Duration::from_millis(300), deliver(&app))
            .await
            .is_err()
    );
    assert_eq!(queue_count(&app, DELIVERIES, "pending").await, 1);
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
async fn p06_u11_targeted_mentions_p06_u13_old_forum_p06_u14_escape_p06_u15_embedded_marker() {
    let (app, _api, server) = tracked().await;
    respond(&server, "GET", "channels/40", thread(40, 999, MARK, false)).await;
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
        "channels/101/threads/archived/public",
        json!({"threads":[]}),
    )
    .await;
    respond(
        &server,
        "POST",
        "channels/101/threads",
        json!({"id":"50","message":{"id":"51"}}),
    )
    .await;
    deliver(&app).await;
    let requests = server.received_requests().await.unwrap();
    let payload: Value = requests.last().unwrap().body_json().unwrap();
    let message = &payload["message"];
    assert_eq!(message["allowed_mentions"]["users"], json!(["11"]));
    let body = message["content"].as_str().unwrap();
    assert!(body.contains(r"\*\*bold\*\*"));
    assert!(body.contains("@\u{200b}everyone"));
    assert!(body.contains(r"\[click\]\(https://example.com\)"));
    assert!(body.contains(r"\[rustkins-pr:42:8\]"));
    assert!(body.ends_with(MARK));
    assert!(payload["name"].as_str().unwrap().ends_with(MARK));
}

#[tokio::test]
async fn p06_u16_classify_failure_and_continue() {
    let (app, api, forum) = fixture().await;
    github(&api, data()).await;
    assert_eq!(
        send(
            &app,
            "check_run",
            &json!({"repository":{"id":42,"full_name":"acme/repo"},
        "check_run":{"pull_requests":[{"number":6},{"number":7}]}})
        )
        .await,
        202
    );
    pull_requests(&app).await.unwrap();
    assert_eq!(queue_count(&app, DELIVERIES, "failed").await, 1);
    assert_eq!(queue_count(&app, DELIVERIES, "completed").await, 1);
    assert_eq!(forum.posts().len(), 1);
}
