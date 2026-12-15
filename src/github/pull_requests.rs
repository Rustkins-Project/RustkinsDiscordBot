use std::collections::BTreeMap;

use anyhow::{Context, Result, ensure};
use chrono::{DateTime, Utc};
use serde::{Deserialize, Serialize};
use serde_json::Value;

use super::{DELIVERIES, GitHub, REMINDERS, enqueue, repo_path};
use crate::{
    App, Location, Post,
    discord::text::{sanitize, truncate, units},
    queue::{self, Job},
};

#[derive(Serialize, Deserialize, sqlx::FromRow, Debug)]
pub(super) struct Key {
    pub repo_id: i64,
    pub repository: String,
    pub number: i64,
}

#[derive(Deserialize)]
struct Identity {
    login: String,
}
#[derive(Deserialize)]
struct Team {
    slug: String,
}
#[derive(Deserialize)]
struct Repo {
    id: i64,
}
#[derive(Deserialize)]
struct Base {
    repo: Repo,
    r#ref: String,
}
#[derive(Deserialize)]
struct Head {
    sha: String,
    r#ref: String,
}
#[derive(Deserialize)]
struct PullRequest {
    title: String,
    body: Option<String>,
    html_url: String,
    user: Identity,
    base: Base,
    head: Head,
    merged: bool,
    draft: bool,
    state: String,
    created_at: DateTime<Utc>,
    comments: u64,
    review_comments: u64,
    requested_reviewers: Vec<Identity>,
    #[serde(default)]
    requested_teams: Vec<Team>,
}

impl PullRequest {
    fn state(&self) -> &'static str {
        if self.merged {
            "merged"
        } else if self.state == "closed" {
            "closed"
        } else if self.draft {
            "draft"
        } else {
            "open"
        }
    }

    fn needs_review(&self) -> bool {
        self.state() == "open"
            && (!self.requested_reviewers.is_empty() || !self.requested_teams.is_empty())
    }

    fn mentions(&self, app: &App) -> Vec<u64> {
        let mut mentions = Vec::new();
        for requested in &self.requested_reviewers {
            if let Some((_, id)) = app
                .cfg
                .team
                .iter()
                .find(|(login, _)| login.eq_ignore_ascii_case(&requested.login))
                && !mentions.contains(id)
            {
                mentions.push(*id);
            }
        }
        mentions
    }
}

struct Snapshot {
    pr: PullRequest,
    checks: &'static str,
    review_count: usize,
    approved: Vec<String>,
    changes: Vec<String>,
}

fn check_summary(runs: &[Value]) -> &'static str {
    if runs.is_empty() {
        "aucun"
    } else if runs.iter().any(|r| {
        matches!(
            r["conclusion"].as_str(),
            Some("failure" | "timed_out" | "cancelled" | "action_required")
        )
    }) {
        "failed"
    } else if runs.iter().any(|r| r["status"] != "completed") {
        "pending"
    } else {
        "success"
    }
}

async fn reviews(github: &GitHub, path: &str) -> Result<Vec<Value>> {
    let mut reviews = Vec::new();
    for page in 1..=20 {
        let mut response = github
            .get(&format!("{path}/reviews?per_page=100&page={page}"))
            .await?;
        let items = response.as_array_mut().context("missing GitHub reviews")?;
        let full = items.len() == 100;
        reviews.append(items);
        if !full {
            return Ok(reviews);
        }
    }
    let overflow = github
        .get(&format!("{path}/reviews?per_page=1&page=2001"))
        .await?;
    ensure!(
        overflow.as_array().is_some_and(Vec::is_empty),
        "GitHub review history exceeds 2000 events"
    );
    Ok(reviews)
}

async fn snapshot(github: &GitHub, key: &Key) -> Result<Snapshot> {
    let base = repo_path(&key.repository)?;
    let path = format!("{base}/pulls/{}", key.number);
    let pr: PullRequest = serde_json::from_value(github.get(&path).await?)?;
    ensure!(
        pr.base.repo.id == key.repo_id,
        "GitHub repository identity changed"
    );
    ensure!(
        matches!(pr.state.as_str(), "open" | "closed"),
        "unknown PR state"
    );
    let reviews = reviews(github, &path).await?;
    let mut latest = BTreeMap::new();
    for review in &reviews {
        let Some(login) = review["user"]["login"].as_str() else {
            continue;
        };
        let Some(state @ ("APPROVED" | "CHANGES_REQUESTED" | "DISMISSED")) =
            review["state"].as_str()
        else {
            continue;
        };
        let submitted = review["submitted_at"].as_str().unwrap_or_default();
        let entry = latest
            .entry(login.to_ascii_lowercase())
            .or_insert((submitted, login, state));
        if entry.0 < submitted {
            *entry = (submitted, login, state);
        }
    }
    let mut approved = Vec::new();
    let mut changes = Vec::new();
    for (_, login, state) in latest.into_values() {
        match state {
            "APPROVED" => approved.push(login.to_string()),
            "CHANGES_REQUESTED" => changes.push(login.to_string()),
            _ => {}
        }
    }
    let checks = github
        .pages(
            &format!("{base}/commits/{}/check-runs", pr.head.sha),
            "check_runs",
            u32::MAX,
        )
        .await?;
    Ok(Snapshot {
        pr,
        checks: check_summary(&checks),
        review_count: reviews.len(),
        approved,
        changes,
    })
}

fn names<'a>(items: impl Iterator<Item = &'a str>, empty: &str) -> String {
    let list = items
        .map(|s| sanitize(s, 100))
        .collect::<Vec<_>>()
        .join(", ");
    if list.is_empty() {
        empty.to_owned()
    } else {
        list
    }
}

fn ping(ids: &[u64]) -> String {
    ids.iter()
        .map(|id| format!("<@{id}>"))
        .collect::<Vec<_>>()
        .join(" ")
}

impl Snapshot {
    fn post(&self, app: &App, key: &Key) -> Post {
        let pr = &self.pr;
        let mentions = pr.mentions(app);
        let marker = format!("[rustkins-pr:{}:{}]", key.repo_id, key.number);
        let mut content = format!(
            "**{} #{} — {}**\n{}\nAuteur : {} · {} → {} · {}\n",
            sanitize(&key.repository, 150),
            key.number,
            sanitize(&pr.title, 200),
            pr.html_url,
            sanitize(&pr.user.login, 100),
            sanitize(&pr.head.r#ref, 150),
            sanitize(&pr.base.r#ref, 150),
            pr.state()
        );
        if let Some(body) = &pr.body
            && !body.trim().is_empty()
        {
            content.push_str(&format!("{}\n", sanitize(body, 401)));
        }
        content.push_str(&format!(
            "Reviewers demandés : {}\nÉquipes demandées : {}\nChecks : {} · Commentaires : {} · Événements de review : {}\nApprobations : {} · Changements demandés : {}\n",
            names(pr.requested_reviewers.iter().map(|u|u.login.as_str()),"aucun"),
            names(pr.requested_teams.iter().map(|t|t.slug.as_str()),"aucune"),
            self.checks, pr.comments.saturating_add(pr.review_comments),self.review_count,
            names(self.approved.iter().map(String::as_str),"aucune"),names(self.changes.iter().map(String::as_str),"aucun")
        ));
        if !mentions.is_empty() {
            content.push_str(&format!("{}\n", ping(&mentions)));
        }
        Post {
            forum: app.cfg.pr_forum,
            marker: marker.clone(),
            title: format!("{} #{} · {}", key.repository, key.number, pr.title),
            content: truncate(&content, 1900 - units(&marker)).to_string(),
            mentions,
            since: pr.created_at.timestamp_millis(),
            ..Post::default()
        }
    }
}

async fn synchronize(app: &App, key: &Key, data: Snapshot) -> Result<()> {
    let old: Option<(String, String)> =
        sqlx::query_as("SELECT thread_id,message_id FROM tracked_pr WHERE repo_id=? AND number=?")
            .bind(key.repo_id)
            .bind(key.number)
            .fetch_optional(&app.db)
            .await?;
    let location = match old {
        Some((thread, message)) => Some(Location {
            forum: app.cfg.pr_forum,
            thread: thread.parse()?,
            message: message.parse()?,
        }),
        None => None,
    };
    let location = app
        .discord
        .post(data.post(app, key), location, true)
        .await?;
    let state = data.pr.state();
    let closed = matches!(state, "closed" | "merged").then(|| app.now());
    sqlx::query(
        "INSERT INTO tracked_pr(repo_id, number, repository, thread_id, message_id, state, created_at, closed_at)
         VALUES (?,?,?,?,?,?,?,?)
         ON CONFLICT(repo_id,number) DO UPDATE SET
             repository=excluded.repository,thread_id=excluded.thread_id,message_id=excluded.message_id,
             state=excluded.state, created_at=excluded.created_at,
             closed_at=CASE WHEN excluded.closed_at IS NOT NULL THEN coalesce(tracked_pr.closed_at,excluded.closed_at) END"
    ).bind(key.repo_id).bind(key.number).bind(&key.repository)
    .bind(location.thread.to_string()).bind(location.message.to_string()).bind(state)
    .bind(data.pr.created_at.timestamp_millis()).bind(closed).execute(&app.db).await?;
    Ok(())
}

#[derive(Serialize, Deserialize)]
struct Reminder {
    #[serde(flatten)]
    key: Key,
    ordinal: i64,
}

async fn reserve(app: &App, key: Key, count: i64) -> Result<()> {
    let data = snapshot(&app.github, &key).await?;
    if !data.pr.needs_review() {
        return synchronize(app, &key, data).await;
    }
    let now = app.now();
    let mut tx = app.db.begin().await?;
    let reserved = sqlx::query(
        "UPDATE tracked_pr SET reminders=reminders+1,reminded_at=?
         WHERE repo_id=? AND number=? AND reminders=? AND state='open'",
    )
    .bind(now)
    .bind(key.repo_id)
    .bind(key.number)
    .bind(count)
    .execute(&mut *tx)
    .await?;
    if reserved.rows_affected() == 1 {
        let id = format!("{}:{}:{}", key.repo_id, key.number, count + 1);
        ensure!(
            enqueue(
                &mut tx,
                REMINDERS,
                &id,
                &Reminder {
                    key,
                    ordinal: count + 1
                },
                now
            )
            .await?,
            "duplicate reminder reservation"
        );
    }
    tx.commit().await?;
    Ok(())
}

async fn remind(app: &App, job: &Job) -> Result<()> {
    let Reminder { key, ordinal } = serde_json::from_str(&job.payload)?;
    let pr = snapshot(&app.github, &key).await?.pr;
    if !pr.needs_review() {
        return Ok(());
    }
    let mentions = pr.mentions(app);
    let teams = if pr.requested_teams.is_empty() {
        String::new()
    } else {
        format!(
            "Équipes : {}",
            names(pr.requested_teams.iter().map(|t| t.slug.as_str()), "")
        )
    };
    let marker = format!(
        "[rustkins-pr-reminder:{}:{}:{ordinal}]",
        key.repo_id, key.number
    );
    let content = format!(
        "Rappel review : {} #{} {} {} {} ",
        key.repository,
        key.number,
        pr.html_url,
        ping(&mentions),
        teams
    );
    app.discord
        .post(
            Post {
                forum: app.cfg.pr_forum,
                title: format!("Rappel review · {} #{}", key.repository, key.number),
                content: truncate(&content, 1999 - units(&marker)).to_owned(),
                marker,
                mentions,
                since: app.now() - 7 * 86_400_000,
                ..Post::default()
            },
            None,
            false,
        )
        .await?;
    Ok(())
}

async fn delivery(app: &App, job: &Job) -> Result<()> {
    let key = serde_json::from_str(&job.payload)?;
    synchronize(app, &key, snapshot(&app.github, &key).await?).await
}

pub async fn pull_requests(app: &App) -> Result<()> {
    for job in queue::due(app, DELIVERIES).await? {
        queue::finish(app, &job, delivery(app, &job).await).await?;
    }
    let candidates: Vec<(i64, String, i64, i64)> = sqlx::query_as(
        "SELECT repo_id,repository,number,reminders FROM tracked_pr
         WHERE state='open' AND reminders<? AND
          ((reminded_at IS NULL AND created_at<=?) OR reminded_at<=?)",
    )
    .bind(app.cfg.max_reminders)
    .bind(app.now() - app.cfg.reminder_delay_hours * 3_600_000)
    .bind(app.now() - app.cfg.reminder_interval_hours * 3_600_000)
    .fetch_all(&app.db)
    .await?;
    for (repo_id, repository, number, count) in candidates {
        if let Err(e) = reserve(
            app,
            Key {
                repo_id,
                repository,
                number,
            },
            count,
        )
        .await
        {
            tracing::warn!(repo_id,number,code=%queue::classify(&e).code,"PR reminder check failed");
        }
    }
    for job in queue::due(app, REMINDERS).await? {
        queue::finish(app, &job, remind(app, &job).await).await?;
    }
    Ok(())
}
