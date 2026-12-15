use anyhow::Result;
use axum::{body::Body, http::Request};
use hmac::{Hmac, Mac};
use serde_json::{Value, json};
use sha2::Sha256;
use std::sync::{Arc, Mutex};
use tower::ServiceExt;
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{method, path, query_param},
};

use super::{
    CI, DELIVERIES, GitHub, INFRA, REMINDERS, RUNS, monitoring, pull_requests, router, workflows,
};
use crate::{App, Discord, Failure, Location, Post, queue};

mod ci;
mod infra;
mod prs;
mod webhooks;

const START: i64 = 1_735_689_600_000; // 2025-01-01 00:00 UTC
const HOUR: i64 = 3_600_000;

#[derive(Default)]
struct Forum {
    posts: Mutex<Vec<Post>>,
    fail: Mutex<Option<Failure>>,
    lose_ack: Mutex<bool>,
}

impl Forum {
    fn posts(&self) -> Vec<Post> {
        self.posts.lock().unwrap().clone()
    }
    fn reject(&self, code: &str, retryable: bool) {
        *self.fail.lock().unwrap() = Some(Failure {
            code: code.into(),
            retryable,
            retry_at: None,
        });
    }
    fn lose_ack(&self) {
        *self.lose_ack.lock().unwrap() = true;
    }
}

#[async_trait::async_trait]
impl Discord for Forum {
    async fn find(&self, forum: u64, marker: &str, _since: i64) -> Result<Option<Location>> {
        Ok(self
            .posts()
            .iter()
            .position(|p| p.forum == forum && p.marker == marker)
            .map(|i| Location {
                forum,
                thread: u64::MAX - i as u64,
                message: u64::MAX - i as u64,
            }))
    }
    async fn post(&self, post: Post, existing: Option<Location>, update: bool) -> Result<Location> {
        if let Some(e) = self.fail.lock().unwrap().take() {
            return Err(e.into());
        }
        let found = self.find(post.forum, &post.marker, post.since).await?;
        if existing.is_some() {
            assert_eq!(existing, found)
        }
        let mut posts = self.posts.lock().unwrap();
        if let Some(loc) = found {
            if update {
                posts[(u64::MAX - loc.thread) as usize] = post;
            }
            return Ok(loc);
        }
        let id = u64::MAX - posts.len() as u64;
        let loc = Location {
            forum: post.forum,
            thread: id,
            message: id,
        };
        posts.push(post);
        if std::mem::take(&mut *self.lose_ack.lock().unwrap()) {
            return Err(Failure {
                code: "timeout".into(),
                retryable: true,
                retry_at: None,
            }
            .into());
        }
        Ok(loc)
    }
    async fn reply(&self, _thread: u64, _content: &str, _marker: &str, _since: i64) -> Result<()> {
        unreachable!()
    }
}

async fn fixture() -> (App, MockServer, Arc<Forum>) {
    let mut app = crate::test_app().await;
    let api = MockServer::start().await;
    let forum = Arc::<Forum>::default();
    app.github = GitHub::for_tests(&api.uri(), "token");
    app.clock = Arc::new(|| START);
    app.discord = forum.clone();
    (app, api, forum)
}

fn advance(app: &mut App, millis: i64) {
    let now = app.now() + millis;
    app.clock = Arc::new(move || now);
}

async fn webhook(app: &App, event: &str, id: &str, body: String, valid: bool) -> u16 {
    webhook_response(app, event, id, body, valid)
        .await
        .status()
        .as_u16()
}

async fn webhook_response(
    app: &App,
    event: &str,
    id: &str,
    body: String,
    valid: bool,
) -> axum::response::Response {
    let mut hmac = Hmac::<Sha256>::new_from_slice(app.cfg.webhook_secret.as_bytes()).unwrap();
    if valid {
        hmac.update(body.as_bytes());
    }
    let signature = format!("sha256={}", hex::encode(hmac.finalize().into_bytes()));
    let request = Request::post("/webhooks/github")
        .header("X-Hub-Signature-256", signature)
        .header("X-GitHub-Delivery", id)
        .header("X-GitHub-Event", event)
        .body(Body::from(body))
        .unwrap();
    router()
        .with_state(app.clone())
        .oneshot(request)
        .await
        .unwrap()
}

async fn send(app: &App, event: &str, data: &Value) -> u16 {
    webhook(
        app,
        event,
        &Uuid::new_v4().to_string(),
        data.to_string(),
        true,
    )
    .await
}

async fn queue_count(app: &App, name: &str, state: &str) -> i64 {
    sqlx::query_scalar("SELECT count(*) FROM queue WHERE name=? AND state=?")
        .bind(name)
        .bind(state)
        .fetch_one(&app.db)
        .await
        .unwrap()
}

async fn endpoint(server: &MockServer, url: &str, data: Value) {
    Mock::given(method("GET"))
        .and(path(url))
        .respond_with(ResponseTemplate::new(200).set_body_json(data))
        .mount(server)
        .await;
}

fn run(number: i64, attempt: i64, conclusion: &str) -> Value {
    json!({"repository":{"id":42,"full_name":"acme/repo"},"action":"completed","workflow_run":{
        "id":100+number,"workflow_id":9,"name":"CI","head_branch":"main","head_sha":"abc123456",
        "html_url": format!("https://github.com/acme/repo/actions/runs/{}",100+number),
        "run_number":number,"run_attempt":attempt,"conclusion":conclusion,"pull_requests":[]
    }})
}
