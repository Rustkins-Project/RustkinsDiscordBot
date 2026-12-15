use super::*;
use crate::discord::fixtures::*;
use std::time::Duration;

const RUNNER: &str = "/orgs/acme/actions/runners/17";
const RUN_PATH: &str = "/repos/acme/repo/actions/runs";
const JOB_PATH: &str = "/repos/acme/repo/actions/runs/8/jobs";

fn runners(app: &mut App) {
    let cfg = Arc::make_mut(&mut app.cfg);
    cfg.runners = vec![("acme".to_string(), 17)];
    cfg.repositories.clear();
}

async fn runner(server: &MockServer, status: &str) {
    server.reset().await;
    endpoint(
        server,
        RUNNER,
        json!({"id":17,"name":"@everyone *build*","status":status}),
    )
    .await;
}

async fn jobs(server: &MockServer, queued: bool) {
    server.reset().await;
    // A run can move between requests. Never fetch its jobs twice.
    endpoint(
        server,
        RUN_PATH,
        json!({"total_count":1,"workflow_runs":[{"id":8}]}),
    )
    .await;
    Mock::given(method("GET")).and(path(JOB_PATH)).and(query_param("filter","latest"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "total_count":2,"jobs":[
                {"id":81,"name":"build","status":if queued{"queued"}else{"completed"},"html_url":"https://github.com/acme/repo/actions/runs/8/job/81"},
                {"id":82,"name":"test","status":"in_progress"}
            ]
        }))).mount(server).await;
}

async fn update(app: &App) {
    monitoring(app).await.unwrap();
}

#[tokio::test]
async fn p08_i01_only_configured_runners_and_queued_jobs_p08_u15_all_targets() {
    let (mut app, api, forum) = fixture().await;
    let cfg = Arc::make_mut(&mut app.cfg);
    cfg.runners = vec![("acme".to_string(), 17)];
    cfg.offline_checks = 1;
    jobs(&api, true).await;
    endpoint(
        &api,
        RUNNER,
        json!({"id":17,"name":"runner","status":"offline"}),
    )
    .await;
    update(&app).await;
    let requests = api.received_requests().await.unwrap();
    assert_eq!(requests.len(), 4);
    assert_eq!(requests[0].url.path(), RUNNER);
    assert!(requests[1].url.query().unwrap().contains("status=queued"));
    assert!(
        requests[2]
            .url
            .query()
            .unwrap()
            .contains("status=in_progress")
    );
    assert_eq!(requests[3].url.path(), JOB_PATH);
    advance(&mut app, HOUR);
    update(&app).await;
    assert_eq!(forum.posts().len(), 2);
    assert!(forum.posts()[1].content.contains("/job/81"));
    api.reset().await;
    endpoint(
        &api,
        RUN_PATH,
        json!({"total_count":101,"workflow_runs":[{"id":8}]}),
    )
    .await;
    update(&app).await;
    let active: i64 = sqlx::query_scalar("SELECT count(*) FROM infra_episode WHERE active=1")
        .fetch_one(&app.db)
        .await
        .unwrap();
    assert_eq!(
        active, 2,
        "an incomplete page or failed request must not resolve an episode"
    );
}

#[tokio::test]
async fn p08_i02_lost_runner_ack_p08_i07_threshold_and_single_recovery() {
    let (mut app, api, forum) = fixture().await;
    runners(&mut app);
    runner(&api, "offline").await;
    update(&app).await;
    assert!(forum.posts().is_empty());
    update(&app).await;
    update(&app).await;
    assert_eq!(forum.posts().len(), 1);
    runner(&api, "online").await;
    update(&app).await;
    update(&app).await;
    assert_eq!(forum.posts().len(), 2);
    runner(&api, "offline").await;
    update(&app).await;
    forum.lose_ack();
    update(&app).await;
    assert_eq!(queue_count(&app, INFRA, "pending").await, 1);
    runner(&api, "online").await;
    update(&app).await;
    assert_eq!(queue_count(&app, INFRA, "completed").await, 4);
    assert!(forum.posts()[3].content.contains("rétabli"));
}

#[tokio::test]
async fn p08_i03_lost_job_ack_p08_i04_observation_based_threshold_and_optional_resolution() {
    for notify in [false, true] {
        let (mut app, api, forum) = fixture().await;
        Arc::make_mut(&mut app.cfg).notify_resolution = notify;
        jobs(&api, true).await;
        update(&app).await;
        advance(&mut app, 19 * 60_000);
        update(&app).await;
        assert!(forum.posts().is_empty());
        advance(&mut app, 60_000);
        forum.lose_ack();
        update(&app).await;
        assert_eq!(forum.posts().len(), 1);
        assert!(forum.posts()[0].content.contains("job:acme/repo:81"));
        jobs(&api, false).await;
        update(&app).await;
        update(&app).await;
        assert_eq!(
            queue_count(&app, INFRA, "completed").await,
            if notify { 2 } else { 1 }
        );
        jobs(&api, true).await;
        update(&app).await;
        advance(&mut app, HOUR);
        update(&app).await;
        update(&app).await;
        assert_eq!(forum.posts().len(), if notify { 3 } else { 2 });
    }
}

#[tokio::test]
async fn p08_i05_requeued_job_cancels_resolution_p08_i08_relapse_cancels_runner_recovery() {
    for is_runner in [false, true] {
        let (mut app, api, forum) = fixture().await;
        Arc::make_mut(&mut app.cfg).notify_resolution = true;
        if is_runner {
            runners(&mut app);
            runner(&api, "offline").await;
        } else {
            jobs(&api, true).await;
        }
        update(&app).await;
        advance(&mut app, HOUR);
        update(&app).await;
        if is_runner {
            runner(&api, "online").await;
        } else {
            jobs(&api, false).await;
        }
        forum.reject("timeout", true);
        update(&app).await;
        assert_eq!(queue_count(&app, INFRA, "pending").await, 1);
        if is_runner {
            runner(&api, "offline").await;
        } else {
            jobs(&api, true).await;
        }
        advance(&mut app, HOUR);
        update(&app).await;
        assert_eq!(queue_count(&app, INFRA, "cancelled").await, 1);
        assert_eq!(forum.posts().len(), 1);
    }
}

#[tokio::test]
async fn p08_i06_job_disappears_p08_i09_runner_recovers_before_alert() {
    for is_runner in [false, true] {
        let (mut app, api, forum) = fixture().await;
        Arc::make_mut(&mut app.cfg).notify_resolution = true;
        if is_runner {
            runners(&mut app);
            runner(&api, "offline").await;
        } else {
            jobs(&api, true).await;
        }
        update(&app).await;
        advance(&mut app, HOUR);
        forum.reject("timeout", true);
        update(&app).await;
        if is_runner {
            runner(&api, "online").await;
        } else {
            jobs(&api, false).await;
        }
        update(&app).await;
        assert_eq!(queue_count(&app, INFRA, "cancelled").await, 1);
        assert!(forum.posts().is_empty());
    }
}

async fn serenity_runner() -> (App, MockServer, MockServer) {
    let (mut app, api, _) = fixture().await;
    runners(&mut app);
    runner(&api, "offline").await;
    update(&app).await;
    let (adapter, server) = discord().await;
    app.discord = adapter;
    (app, api, server)
}

#[tokio::test]
async fn p08_u10_existing_marker_p08_u12_sanitized_message_with_no_pings() {
    let (app, _api, server) = serenity_runner().await;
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
        "channels/104/threads/archived/public",
        json!({"threads":[]}),
    )
    .await;
    respond(
        &server,
        "POST",
        "channels/104/threads",
        json!({"id":"50","message":{"id":"50"}}),
    )
    .await;
    update(&app).await;
    let requests = server.received_requests().await.unwrap();
    let payload: Value = requests.last().unwrap().body_json().unwrap();
    let message_body = &payload["message"];
    let text = message_body["content"].as_str().unwrap();
    assert!(text.contains("@\u{200b}everyone"));
    assert!(text.contains(r"\*build\*"));
    assert_eq!(message_body["allowed_mentions"]["parse"], json!([]));
    assert_eq!(message_body["allowed_mentions"]["users"], json!([]));
    let marker = text.lines().last().unwrap();
    assert!(marker.starts_with("[rustkins-infra:"));
    server.reset().await;
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[thread(50,104,marker,false)]}),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/50/messages/50",
        message(50, 99, marker),
    )
    .await;
    sqlx::query("UPDATE queue SET state='pending' WHERE name=?")
        .bind(INFRA)
        .execute(&app.db)
        .await
        .unwrap();
    update(&app).await;
    assert_eq!(queue_count(&app, INFRA, "completed").await, 1);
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
async fn p08_u11_forbidden_p08_u13_rate_limit_and_cancellation() {
    for status in [403, 429] {
        let (app, _api, server) = serenity_runner().await;
        failure(&server, "GET", "users/@me", status, 50013).await;
        update(&app).await;
        assert_eq!(
            queue_count(
                &app,
                INFRA,
                if status == 403 { "failed" } else { "pending" }
            )
            .await,
            1
        );
        assert_eq!(server.received_requests().await.unwrap().len(), 1);
    }
    let (app, _api, server) = serenity_runner().await;
    route("GET", "users/@me")
        .respond_with(ResponseTemplate::new(200).set_delay(Duration::from_secs(5)))
        .mount(&server)
        .await;
    assert!(
        tokio::time::timeout(Duration::from_millis(300), update(&app))
            .await
            .is_err()
    );
    assert_eq!(queue_count(&app, INFRA, "pending").await, 1);
}

#[tokio::test]
async fn p08_u14_independent_sources_and_delivery_failures() {
    let (mut app, api, forum) = fixture().await;
    let cfg = Arc::make_mut(&mut app.cfg);
    cfg.runners = vec![("acme".into(), 16), ("acme".into(), 17)];
    cfg.offline_checks = 1;
    cfg.repositories.insert(0, "missing/repo".into());
    jobs(&api, true).await;
    endpoint(
        &api,
        RUNNER,
        json!({"id":17,"name":"runner","status":"offline"}),
    )
    .await;
    forum.reject("discord_http_403", false);
    update(&app).await;
    advance(&mut app, HOUR);
    update(&app).await;
    assert_eq!(queue_count(&app, INFRA, "failed").await, 1);
    assert_eq!(queue_count(&app, INFRA, "completed").await, 1);
}
