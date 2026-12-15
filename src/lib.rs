use anyhow::Result;
use serde_json::Value;
use sqlx::SqlitePool;
use std::sync::Arc;
pub mod activity;
pub mod config;
pub mod discord;
pub mod github;
pub mod http;
pub mod questions;
pub mod queue;
pub mod retention;
pub mod storage;
pub use config::Config;

#[derive(Clone)]
pub struct App {
    pub db: SqlitePool,
    pub cfg: Arc<Config>,
    pub discord: Arc<dyn Discord>,
    pub github: github::GitHub,
    pub client: reqwest::Client,
    pub clock: Arc<dyn Fn() -> i64 + Send + Sync>,
    pub limits: Arc<http::Limits>,
}
impl App {
    pub fn now(&self) -> i64 {
        (self.clock)()
    }
}

#[derive(Clone, Debug, Default)]
pub struct Post {
    pub forum: u64,
    pub title: String,
    pub content: String,
    pub marker: String,
    pub since: i64,
    pub mentions: Vec<u64>,
    pub embeds: Vec<Value>,
}
#[derive(Clone, Copy, Debug, serde::Serialize, serde::Deserialize, PartialEq, Eq)]
pub struct Location {
    pub forum: u64,
    pub thread: u64,
    pub message: u64,
}

#[async_trait::async_trait]
pub trait Discord: Send + Sync {
    async fn find(&self, forum: u64, marker: &str, since: i64) -> Result<Option<Location>>;
    // Ensure marker suffix in title + content. Callers supply title/content WITHOUT marker.
    // If update, modify an existing post even if found via marker.
    async fn post(&self, post: Post, existing: Option<Location>, update: bool) -> Result<Location>;
    // Caller supplies content WITHOUT marker. Check for marker before sending.
    async fn reply(&self, thread: u64, content: &str, marker: &str, since: i64) -> Result<()>;
}

#[derive(Clone, Debug)]
pub struct Failure {
    pub code: String,
    pub retryable: bool,
    pub retry_at: Option<i64>,
}
impl std::fmt::Display for Failure {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(&self.code)
    }
}
impl std::error::Error for Failure {}

impl App {
    pub fn new(db: SqlitePool, cfg: Config) -> Result<Self> {
        Ok(Self {
            db,
            discord: discord::new(&cfg),
            github: github::GitHub::new(&cfg),
            client: reqwest::Client::builder()
                .redirect(reqwest::redirect::Policy::none())
                .build()?,
            cfg: Arc::new(cfg),
            clock: Arc::new(|| chrono::Utc::now().timestamp_millis()),
            limits: Default::default(),
        })
    }
}

#[cfg(test)]
pub async fn test_app() -> App {
    let db = storage::open(":memory:", true).await.unwrap();
    storage::migrate(&db).await.unwrap();
    App::new(db, config::test_settings().load().unwrap()).unwrap()
}
