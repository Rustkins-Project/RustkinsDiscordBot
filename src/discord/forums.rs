use super::text::{post_name, truncate, units};
use crate::{Discord, Failure, Location, Post};
use anyhow::{Result, ensure};
use chrono::{DateTime, Utc};
use serde::{Deserialize, de::DeserializeOwned};
use serde_json::{Value, json};
use serenity::{
    all::{ChannelId, CreateAllowedMentions, GuildId, MessageId, UserId},
    http::{
        Http, HttpError,
        LightMethod::{Get, Patch, Post as Create},
        Request, Route,
    },
};
use std::time::Duration;
use tokio::sync::OnceCell;

const GRACE_MS: i64 = 3_600_000;
const PAGE_SIZE: usize = 100;
const MAX_PAGES: usize = 5;

pub(super) struct Forums {
    http: Http,
    guild: GuildId,
    bot: OnceCell<UserId>,
}

// Retain only the fields used for reconciliation. In particular keep Discord's
// nested starter message ID, which Serenity's GuildChannel does not expose.
#[derive(Deserialize)]
struct Identity {
    id: UserId,
}
#[derive(Deserialize)]
struct Message {
    id: MessageId,
    author: Identity,
    content: String,
    timestamp: DateTime<Utc>,
}
#[derive(Deserialize)]
struct Starter {
    id: MessageId,
}
#[derive(Deserialize)]
struct Created {
    id: ChannelId,
    message: Starter,
}
#[derive(Deserialize)]
struct Metadata {
    archived: bool,
    archive_timestamp: DateTime<Utc>,
}
#[derive(Deserialize)]
struct Thread {
    id: ChannelId,
    parent_id: Option<ChannelId>,
    name: String,
    thread_metadata: Option<Metadata>,
}
#[derive(Deserialize)]
struct Page {
    threads: Vec<Thread>,
    #[serde(default)]
    has_more: bool,
}

pub(crate) fn missing(error: &anyhow::Error) -> bool {
    matches!(error.downcast_ref::<serenity::Error>(),
        Some(serenity::Error::Http(HttpError::UnsuccessfulRequest(response)))
        if response.status_code.as_u16() == 404 && matches!(response.error.code, 10003 | 10008))
}

fn classify(error: serenity::Error) -> anyhow::Error {
    let (code, retryable) = match &error {
        serenity::Error::Http(HttpError::UnsuccessfulRequest(response)) => {
            let status = response.status_code.as_u16();
            (
                format!("discord_http_{status}"),
                matches!(status, 408 | 425 | 429 | 500..),
            )
        }
        serenity::Error::Json(_) | serenity::Error::Decode(..) => {
            ("invalid_provider_payload".into(), false)
        }
        _ => ("network_error".into(), true),
    };
    anyhow::Error::new(error).context(Failure {
        code,
        retryable,
        retry_at: None,
    })
}

fn payload(content: &str, marker: &str, users: &[u64], embeds: &[Value]) -> Result<Value> {
    ensure!(!marker.is_empty() && units(marker) < 2000, "Invalid marker");
    // A truncated question preview already budgets the exact marker suffix.
    let separator =
        if content.ends_with([' ', '\n', '\r']) || marker.starts_with("[rustkins-question:") {
            ""
        } else {
            "\n"
        };
    let body = truncate(content, 2000 - units(marker) - separator.len());
    let mentions = CreateAllowedMentions::new()
        .users(users.iter().copied())
        .replied_user(false);
    Ok(json!({
        "content": format!("{body}{separator}{marker}"),
        "allowed_mentions": mentions,
        "embeds": embeds,
    }))
}

impl Forums {
    pub(super) fn new(http: Http, guild: u64) -> Self {
        Self {
            http,
            guild: GuildId::new(guild),
            bot: OnceCell::new(),
        }
    }

    async fn request<T: DeserializeOwned>(&self, request: Request<'_>) -> Result<T> {
        tokio::time::timeout(Duration::from_secs(60), self.http.fire(request))
            .await
            .map_err(|_| Failure {
                code: "timeout".into(),
                retryable: true,
                retry_at: None,
            })?
            .map_err(classify)
    }

    async fn bot_id(&self) -> Result<UserId> {
        self.bot
            .get_or_try_init(|| async {
                let current: Identity = self.request(Request::new(Route::UserMe, Get)).await?;
                Ok::<UserId, anyhow::Error>(current.id)
            })
            .await
            .copied()
    }

    async fn matches_post(
        &self,
        thread: &Thread,
        marker: &str,
        bot: UserId,
    ) -> Result<Option<Location>> {
        // A forum starter shares the thread's snowflake when discovering it by name.
        let route = Route::ChannelMessage {
            channel_id: thread.id,
            message_id: MessageId::new(thread.id.get()),
        };
        let message = match self.request::<Message>(Request::new(route, Get)).await {
            Err(error) if missing(&error) => return Ok(None),
            result => result?,
        };
        if message.author.id != bot || !message.content.ends_with(marker) {
            return Ok(None);
        }
        Ok(thread.parent_id.map(|forum| Location {
            forum: forum.get(),
            thread: thread.id.get(),
            message: message.id.get(),
        }))
    }

    async fn has_reply(&self, id: u64, marker: &str, since: i64) -> Result<bool> {
        let bot = self.bot_id().await?;
        let route = Route::ChannelMessages {
            channel_id: ChannelId::new(id),
        };
        let mut params = vec![("limit", PAGE_SIZE.to_string())];
        for _ in 0..MAX_PAGES {
            let messages: Vec<Message> = self
                .request(Request::new(route, Get).params(Some(params)))
                .await?;
            ensure!(messages.len() <= PAGE_SIZE, "Invalid Discord message page");
            for message in &messages {
                if message.timestamp.timestamp_millis() < since.saturating_sub(GRACE_MS) {
                    return Ok(false);
                }
                if message.author.id == bot && message.content.ends_with(marker) {
                    return Ok(true);
                }
            }
            if messages.len() < PAGE_SIZE {
                break;
            }
            params = vec![
                ("limit", PAGE_SIZE.to_string()),
                ("before", messages[PAGE_SIZE - 1].id.to_string()),
            ];
        }
        Ok(false)
    }

    async fn edit(&self, location: Location, message: &Value) -> Result<bool> {
        let channel_id = ChannelId::new(location.thread);
        let route = Route::Channel { channel_id };
        let thread: Thread = self.request(Request::new(route, Get)).await?;
        if thread.parent_id.map(ChannelId::get) != Some(location.forum) {
            return Ok(false);
        }
        if thread.thread_metadata.is_some_and(|meta| meta.archived) {
            self.request::<Value>(
                Request::new(route, Patch)
                    .body(Some(serde_json::to_vec(&json!({"archived":false}))?)),
            )
            .await?;
        }
        let route = Route::ChannelMessage {
            channel_id,
            message_id: MessageId::new(location.message),
        };
        self.request::<Value>(Request::new(route, Patch).body(Some(serde_json::to_vec(message)?)))
            .await?;
        Ok(true)
    }

    async fn reuse(&self, location: Location, message: &Value, update: bool) -> Result<bool> {
        if !update {
            return Ok(true);
        }
        match self.edit(location, message).await {
            Err(error) if missing(&error) => Ok(false),
            other => other,
        }
    }
}

#[async_trait::async_trait]
impl Discord for Forums {
    async fn find(&self, forum: u64, marker: &str, since: i64) -> Result<Option<Location>> {
        ensure!(!marker.is_empty(), "Missing marker");
        let bot = self.bot_id().await?;
        let channel_id = ChannelId::new(forum);
        let active = Route::GuildThreadsActive {
            guild_id: self.guild,
        };
        let page: Page = self.request(Request::new(active, Get)).await?;
        for thread in &page.threads {
            if thread.parent_id == Some(channel_id)
                && thread.name.ends_with(marker)
                && let Some(location) = self.matches_post(thread, marker, bot).await?
            {
                return Ok(Some(location));
            }
        }

        // Public archives use an ISO-8601 timestamp as cursor, unlike messages.
        let route = Route::ChannelArchivedPublicThreads { channel_id };
        let mut before: Option<DateTime<Utc>> = None;
        loop {
            let mut params = vec![("limit", PAGE_SIZE.to_string())];
            if let Some(cursor) = before {
                params.push((
                    "before",
                    cursor.to_rfc3339_opts(chrono::SecondsFormat::AutoSi, true),
                ));
            }
            let page: Page = self
                .request(Request::new(route, Get).params(Some(params)))
                .await?;
            let mut oldest = None;
            for thread in &page.threads {
                let timestamp = thread
                    .thread_metadata
                    .as_ref()
                    .ok_or_else(|| anyhow::anyhow!("Missing archive metadata"))?
                    .archive_timestamp;
                if timestamp.timestamp_millis() < since.saturating_sub(GRACE_MS) {
                    return Ok(None);
                }
                oldest = Some(timestamp);
                if thread.parent_id == Some(channel_id)
                    && thread.name.ends_with(marker)
                    && let Some(location) = self.matches_post(thread, marker, bot).await?
                {
                    return Ok(Some(location));
                }
            }
            if !page.has_more {
                return Ok(None);
            }
            ensure!(
                oldest.is_some() && (before.is_none() || oldest < before),
                "Incomplete Discord archive page"
            );
            before = oldest;
        }
    }

    async fn post(&self, post: Post, existing: Option<Location>, update: bool) -> Result<Location> {
        let message = payload(&post.content, &post.marker, &post.mentions, &post.embeds)?;
        if let Some(current) = existing.filter(|loc| loc.forum == post.forum)
            && self.reuse(current, &message, update).await?
        {
            return Ok(current);
        }
        if let Some(found) = self.find(post.forum, &post.marker, post.since).await?
            && self.reuse(found, &message, update).await?
        {
            return Ok(found);
        }
        let route = Route::ChannelThreads {
            channel_id: ChannelId::new(post.forum),
        };
        let data = json!({"name": post_name(&post.title, &post.marker)?, "message": message});
        let created: Created = self
            .request(Request::new(route, Create).body(Some(serde_json::to_vec(&data)?)))
            .await?;
        Ok(Location {
            forum: post.forum,
            thread: created.id.get(),
            message: created.message.id.get(),
        })
    }

    async fn reply(&self, thread: u64, content: &str, marker: &str, since: i64) -> Result<()> {
        if !self.has_reply(thread, marker, since).await? {
            let route = Route::ChannelMessages {
                channel_id: ChannelId::new(thread),
            };
            let data = payload(content, marker, &[], &[])?;
            self.request::<Value>(
                Request::new(route, Create).body(Some(serde_json::to_vec(&data)?)),
            )
            .await?;
        }
        Ok(())
    }
}
