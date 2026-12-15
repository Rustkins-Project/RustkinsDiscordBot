use super::fixtures::*;
use crate::{Location, Post, queue};
use serde_json::{Value, json};
use std::time::Duration;
use wiremock::{
    MockServer, ResponseTemplate,
    matchers::{body_partial_json, query_param, query_param_is_missing},
};

const MARK: &str = "[rustkins-pr:id]";
const LOC: Location = Location {
    forum: 102,
    thread: 40,
    message: 41,
};

fn post() -> Post {
    Post {
        forum: 102,
        title: "Test".into(),
        content: "Contenu".into(),
        marker: MARK.into(),
        mentions: vec![11],
        embeds: vec![json!({"description":"test"})],
        ..Default::default()
    }
}

#[tokio::test]
async fn p03_u01_cancellation_stops_scan() {
    let (api, server) = discord().await;
    identity(&server).await;
    let pending = route("GET", "guilds/1/threads/active")
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"threads":[]}))
                .set_delay(Duration::from_secs(3)),
        )
        .expect(1)
        .mount_as_scoped(&server)
        .await;
    tokio::select! {
        () = pending.wait_until_satisfied() => (),
        _ = api.find(102, MARK, 0) => panic!("search finished before cancellation"),
    }
    assert_eq!(server.received_requests().await.unwrap().len(), 2);
}

#[tokio::test]
async fn p03_u02_bounded_page_and_cached_bot() {
    let (api, server) = discord().await;
    identity(&server).await;
    route("GET", "channels/40/messages")
        .and(query_param("limit", "100"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!([message(41, 99, MARK)])))
        .expect(2)
        .mount(&server)
        .await;
    for _ in 0..2 {
        api.reply(40, "test", MARK, 0).await.unwrap();
    }
}

#[tokio::test]
async fn p03_u03_confirm_bot_owned_post_even_in_public_archives() {
    let (api, server) = discord().await;
    identity(&server).await;
    let active = [
        thread(1, 110, MARK, false),
        thread(2, 102, "not a match", false),
        thread(3, 102, MARK, false),
        thread(4, 102, MARK, false),
    ];
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":active}),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/3/messages/3",
        message(3, 11, MARK),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/4/messages/4",
        message(4, 99, "wrong"),
    )
    .await;
    let archives = "channels/102/threads/archived/public";
    route("GET", archives)
        .and(query_param_is_missing("before"))
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"threads":[thread(5,102,"old",true)],"has_more":true})),
        )
        .expect(1)
        .mount(&server)
        .await;
    route("GET", archives)
        .and(query_param("before", "2026-01-02T00:00:00Z"))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(json!({"threads":[thread(40,102,MARK,true)]})),
        )
        .expect(1)
        .mount(&server)
        .await;
    respond(
        &server,
        "GET",
        "channels/40/messages/40",
        message(41, 99, MARK),
    )
    .await;
    assert_eq!(api.find(102, MARK, 0).await.unwrap(), Some(LOC));
}

fn full_page() -> Vec<Value> {
    (1..=100).rev().map(|id| message(id, 99, "wrong")).collect()
}

#[tokio::test]
async fn p03_u04_marker_on_second_page() {
    let (api, server) = discord().await;
    identity(&server).await;
    let path = "channels/40/messages";
    route("GET", path)
        .and(query_param_is_missing("before"))
        .respond_with(ResponseTemplate::new(200).set_body_json(full_page()))
        .expect(1)
        .mount(&server)
        .await;
    route("GET", path)
        .and(query_param("before", "1"))
        .respond_with(ResponseTemplate::new(200).set_body_json([message(101, 99, MARK)]))
        .expect(1)
        .mount(&server)
        .await;
    api.reply(40, "ok", MARK, 0).await.unwrap();
}

#[tokio::test]
async fn p03_u05_max_five_pages() {
    let (api, server) = discord().await;
    identity(&server).await;
    route("GET", "channels/40/messages")
        .and(query_param("limit", "100"))
        .respond_with(ResponseTemplate::new(200).set_body_json(full_page()))
        .expect(5)
        .mount(&server)
        .await;
    respond(&server, "POST", "channels/40/messages", json!({})).await;
    api.reply(40, "ok", MARK, 0).await.unwrap();
}

#[tokio::test]
async fn p03_u06_ignore_older_than_grace() {
    let (api, server) = discord().await;
    identity(&server).await;
    respond(
        &server,
        "GET",
        "channels/40/messages",
        json!([message(41, 99, MARK)]),
    )
    .await;
    respond(&server, "POST", "channels/40/messages", json!({})).await;
    api.reply(
        40,
        "ok",
        MARK,
        chrono::DateTime::parse_from_rfc3339("2026-01-02T01:00:01Z")
            .unwrap()
            .timestamp_millis(),
    )
    .await
    .unwrap();
}

async fn expect_create(server: &MockServer) {
    empty_forum(server).await;
    respond(
        server,
        "POST",
        "channels/102/threads",
        json!({"id":"50","message":{"id":"51"}}),
    )
    .await;
}

#[tokio::test]
async fn p03_u07_deleted_message_replaced() {
    let (api, server) = discord().await;
    respond(&server, "GET", "channels/40", thread(40, 102, MARK, false)).await;
    failure(&server, "PATCH", "channels/40/messages/41", 404, 10008).await;
    expect_create(&server).await;
    let new = api.post(post(), Some(LOC), true).await.unwrap();
    assert_eq!((new.thread, new.message), (50, 51));
}

#[tokio::test]
async fn p03_u08_deleted_or_changed_channel() {
    for deleted in [false, true] {
        let (api, server) = discord().await;
        if deleted {
            failure(&server, "GET", "channels/40", 404, 10003).await;
        } else {
            respond(&server, "GET", "channels/40", thread(40, 123, MARK, false)).await;
        }
        expect_create(&server).await;
        assert_eq!(api.post(post(), Some(LOC), true).await.unwrap().thread, 50);
    }
}

#[tokio::test]
async fn p03_u09_only_precise_404s_allow_repair() {
    for status in [403, 404, 429] {
        let (api, server) = discord().await;
        failure(&server, "GET", "channels/40", status, 50013).await;
        let err = api.post(post(), Some(LOC), true).await.unwrap_err();
        let problem = queue::classify(&err);
        assert_eq!(problem.code, format!("discord_http_{status}"));
        assert_eq!(problem.retryable, status == 429);
        assert_eq!(server.received_requests().await.unwrap().len(), 1);
    }
}

async fn edit_thread(archived: bool) {
    let (api, server) = discord().await;
    respond(
        &server,
        "GET",
        "channels/40",
        thread(40, 102, MARK, archived),
    )
    .await;
    if archived {
        route("PATCH", "channels/40")
            .and(body_partial_json(json!({"archived":false})))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({})))
            .expect(1)
            .mount(&server)
            .await;
    }
    respond(&server, "PATCH", "channels/40/messages/41", json!({})).await;
    assert_eq!(api.post(post(), Some(LOC), true).await.unwrap(), LOC);
    let requests = server.received_requests().await.unwrap();
    assert_eq!(requests.len(), if archived { 3 } else { 2 });
    let body: Value = requests.last().unwrap().body_json().unwrap();
    assert_eq!(body["content"], format!("Contenu\n{MARK}"));
    assert_eq!(body["allowed_mentions"]["parse"], json!([]));
    assert_eq!(body["allowed_mentions"]["users"], json!(["11"]));
    assert_eq!(body["embeds"][0]["description"], "test");
}

#[tokio::test]
async fn p03_u14_no_reopening_when_active() {
    edit_thread(false).await;
}

#[tokio::test]
async fn p03_u15_reopen_before_editing_archived() {
    edit_thread(true).await;
}

#[tokio::test]
async fn missing_reference_reuses_existing_post_before_creating() {
    let (api, server) = discord().await;
    failure(&server, "GET", "channels/40", 404, 10003).await;
    identity(&server).await;
    let active = thread(50, 102, MARK, false);
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[active]}),
    )
    .await;
    respond(
        &server,
        "GET",
        "channels/50/messages/50",
        message(51, 99, MARK),
    )
    .await;
    respond(&server, "GET", "channels/50", active).await;
    respond(&server, "PATCH", "channels/50/messages/51", json!({})).await;
    assert_eq!(api.post(post(), Some(LOC), true).await.unwrap().message, 51);
}
