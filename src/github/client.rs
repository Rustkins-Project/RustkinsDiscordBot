use std::{path::PathBuf, sync::Arc, time::Duration};

use anyhow::{Context, Result, ensure};
use chrono::{DateTime, Utc};
use jsonwebtoken::{Algorithm, EncodingKey, Header, encode};
use reqwest::{Client, Response, header::HeaderMap};
use serde::Deserialize;
use serde_json::{Value, json};
use tokio::sync::Mutex;

#[derive(Clone)]
pub struct GitHub {
    client: Client,
    base: String,
    app_id: u64,
    installation: u64,
    key: PathBuf,
    token: Arc<Mutex<Option<Token>>>,
}

#[derive(Deserialize)]
struct Token {
    token: String,
    expires_at: DateTime<Utc>,
}

impl GitHub {
    pub fn new(cfg: &crate::Config) -> Self {
        Self::build(
            &cfg.github_url,
            cfg.app_id,
            cfg.installation_id,
            cfg.private_key.clone().into(),
        )
        .expect("initialize GitHub HTTP client")
    }

    fn build(base: &str, app_id: u64, installation: u64, key: PathBuf) -> Result<Self> {
        let client = Client::builder()
            .user_agent("RustkinsDiscordBot/1.0")
            .timeout(Duration::from_secs(100))
            .build()?;
        Ok(Self {
            client,
            base: base.trim_end_matches('/').to_owned(),
            app_id,
            installation,
            key,
            token: Arc::default(),
        })
    }

    #[cfg(test)]
    pub fn for_tests(url: &str, token: &str) -> Self {
        let mut github = Self::build(url, 0, 0, PathBuf::new()).unwrap();
        github.token = Arc::new(Mutex::new(Some(Token {
            token: token.to_string(),
            expires_at: DateTime::<Utc>::MAX_UTC,
        })));
        github
    }

    async fn installation_token(&self) -> Result<String> {
        // Hold the mutex through the exchange. Parallel workers then share one refresh.
        let mut cache = self.token.lock().await;
        let now = Utc::now();
        if let Some(t) = &*cache
            && t.expires_at > now + chrono::Duration::minutes(2)
        {
            return Ok(t.token.clone());
        }
        let private_key = tokio::fs::read(&self.key).await?;
        let jwt = encode(
            &Header::new(Algorithm::RS256),
            &json!({
                "iat": now.timestamp() - 60, "exp": now.timestamp() + 540,
                "iss": self.app_id.to_string(),
            }),
            &EncodingKey::from_rsa_pem(&private_key)?,
        )?;
        let endpoint = format!(
            "{}/app/installations/{}/access_tokens",
            self.base, self.installation
        );
        let response = self.request(self.client.post(endpoint), &jwt).await?;
        let token: Token = serde_json::from_slice(&response.bytes().await?)?;
        let result = token.token.clone();
        *cache = Some(token);
        Ok(result)
    }

    async fn request(&self, request: reqwest::RequestBuilder, token: &str) -> Result<Response> {
        let response = request
            .bearer_auth(token)
            .header("Accept", "application/vnd.github+json")
            .header("X-GitHub-Api-Version", "2022-11-28")
            .send()
            .await?;
        if response.status().is_success() {
            return Ok(response);
        }
        let status = response.status().as_u16();
        let headers = response.headers().clone();
        let body = response.json::<Value>().await.unwrap_or_default();
        let message = body["message"].as_str().unwrap_or_default();
        let (limited, retry_at) = quota(status, &headers, message, Utc::now().timestamp_millis());
        let retryable = limited || matches!(status, 408 | 425 | 429 | 500..=599);
        Err(crate::Failure {
            code: format!("github_http_{status}"),
            retryable,
            retry_at: retry_at.filter(|_| retryable),
        }
        .into())
    }

    pub async fn get(&self, path: &str) -> Result<Value> {
        let token = self.installation_token().await?;
        let url = format!("{}/{}", self.base, path.trim_start_matches('/'));
        let response = self.request(self.client.get(url), &token).await?;
        Ok(serde_json::from_slice(&response.bytes().await?)?)
    }

    /// GitHub encodes named, paged collections as {total_count, <key>: [...]}.
    /// A partial list must never resolve incidents for the missing jobs.
    pub(super) async fn pages(&self, path: &str, key: &str, limit: u32) -> Result<Vec<Value>> {
        let separator = if path.contains('?') { '&' } else { '?' };
        let mut values = Vec::new();
        for page in 1..=limit {
            let url = format!("{path}{separator}per_page=100&page={page}");
            let mut response = self.get(&url).await?;
            let total = response["total_count"]
                .as_u64()
                .context("missing total_count")?;
            let items = response[key].as_array_mut().context("missing items")?;
            let count = items.len();
            values.append(items);
            if values.len() as u64 >= total {
                return Ok(values);
            }
            ensure!(count == 100, "incomplete GitHub page");
        }
        anyhow::bail!("GitHub {key} exceeds the {limit}-page limit")
    }
}

fn quota(status: u16, headers: &HeaderMap, message: &str, now: i64) -> (bool, Option<i64>) {
    let get = |key: &str| headers.get(key)?.to_str().ok();
    let mut due = get("retry-after").and_then(|v| {
        if let Ok(seconds) = v.parse::<i64>() {
            return now.checked_add(seconds.checked_mul(1000)?);
        }
        httpdate::parse_http_date(v)
            .ok()
            .map(|d| DateTime::<Utc>::from(d).timestamp_millis())
    });
    let message = message.to_ascii_lowercase();
    let limited = status == 429
        || (status == 403
            && (due.is_some()
                || get("x-ratelimit-remaining") == Some("0")
                || message.contains("rate limit")
                || message.contains("abuse detection")));
    if limited {
        let reset = get("x-ratelimit-reset").and_then(|v| v.parse::<i64>().ok()?.checked_mul(1000));
        due = due.max(reset).or(Some(now + 60_000));
    }
    (limited, due)
}
