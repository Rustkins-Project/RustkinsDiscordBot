//! Exercise the real Serenity HTTP adapter against a private loopback server.
use super::forums::Forums;
use crate::Discord;
use serde_json::{Value, json};
use serenity::http::HttpBuilder;
use std::sync::Arc;
use wiremock::{
    Mock, MockBuilder, MockServer, ResponseTemplate,
    matchers::{method, path_regex},
};

pub async fn discord() -> (Arc<dyn Discord>, MockServer) {
    let server = MockServer::start().await;
    let http = HttpBuilder::new("offline-test")
        .proxy(server.uri())
        .ratelimiter_disabled(true)
        .build();
    (Arc::new(Forums::new(http, 1)), server)
}

pub fn route(verb: &str, path: &str) -> MockBuilder {
    Mock::given(method(verb)).and(path_regex(format!("/{path}$")))
}

pub async fn respond(server: &MockServer, verb: &str, path: &str, data: Value) {
    route(verb, path)
        .respond_with(ResponseTemplate::new(200).set_body_json(data))
        .expect(1)
        .mount(server)
        .await;
}

pub async fn identity(server: &MockServer) {
    respond(server, "GET", "users/@me", json!({"id":"99"})).await;
}

pub async fn empty_forum(server: &MockServer) {
    identity(server).await;
    for path in [
        "guilds/1/threads/active",
        "channels/102/threads/archived/public",
    ] {
        respond(server, "GET", path, json!({"threads":[]})).await;
    }
}

pub fn thread(id: u64, parent: u64, marker: &str, archived: bool) -> Value {
    json!({"id":id.to_string(),"parent_id":parent.to_string(),"name":format!("Titre {marker}"),
        "thread_metadata":{"archived":archived,"archive_timestamp":"2026-01-02T00:00:00Z"}})
}

pub fn message(id: u64, author: u64, marker: &str) -> Value {
    json!({"id":id.to_string(),"author":{"id":author.to_string()},"content":format!("texte {marker}"),
        "timestamp":"2026-01-02T00:00:00Z"})
}

pub async fn failure(server: &MockServer, verb: &str, path: &str, status: u16, code: i64) {
    route(verb, path)
        .respond_with(
            ResponseTemplate::new(status)
                .set_body_json(json!({"code":code,"message":"provider error"})),
        )
        .expect(1)
        .mount(server)
        .await;
}
