use std::collections::{BTreeMap, BTreeSet};

use anyhow::{Context, Result, ensure};
use serde::{Deserialize, Serialize};
use sqlx::SqliteConnection;
use uuid::Uuid;

use super::{GitHub, INFRA, enqueue, marker, reconcile, repo_path};
use crate::{
    App, Post,
    discord::text::sanitize,
    queue::{self, Job},
};

#[derive(Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
enum Kind {
    RunnerOffline,
    RunnerOnline,
    JobQueued,
    JobResolved,
}

#[derive(Serialize, Deserialize)]
struct Notice {
    subject: String,
    episode: i64,
    name: String,
    url: String,
    kind: Kind,
}

impl Notice {
    fn post(self, app: &App, job: &Job) -> Post {
        let title = match self.kind {
            Kind::RunnerOffline => "🔴 Runner GitHub Actions hors ligne",
            Kind::RunnerOnline => "🟢 Runner GitHub Actions rétabli",
            Kind::JobQueued => "🟠 Job GitHub Actions en attente prolongée",
            Kind::JobResolved => "🟢 Job GitHub Actions débloqué",
        };
        Post {
            forum: app.cfg.infra_forum,
            title: format!("Infrastructure · {}", self.name),
            content: format!(
                "**{title}**\n{}\n{}\n{}\n",
                sanitize(&self.subject, 150),
                sanitize(&self.name, 200),
                self.url
            ),
            marker: marker(INFRA, &job.id),
            since: job.created,
            ..Post::default()
        }
    }
}

struct Target {
    name: String,
    url: String,
}

async fn queued_jobs(github: &GitHub, repository: &str) -> Result<BTreeMap<String, Target>> {
    let path = format!("{}/actions/runs", repo_path(repository)?);
    let mut runs = BTreeSet::new();
    for status in ["queued", "in_progress"] {
        for run in github
            .pages(&format!("{path}?status={status}"), "workflow_runs", 10)
            .await?
        {
            runs.insert(run["id"].as_u64().context("missing GitHub run id")?);
        }
    }
    let mut result = BTreeMap::new();
    for id in runs {
        for job in github
            .pages(&format!("{path}/{id}/jobs?filter=latest"), "jobs", 20)
            .await?
        {
            if job["status"]
                .as_str()
                .context("missing GitHub job status")?
                != "queued"
            {
                continue;
            }
            let job_id = job["id"].as_u64().context("missing GitHub job id")?;
            result.insert(
                format!("job:{repository}:{job_id}"),
                Target {
                    name: job["name"]
                        .as_str()
                        .context("missing GitHub job name")?
                        .into(),
                    url: job["html_url"]
                        .as_str()
                        .context("missing GitHub job URL")?
                        .into(),
                },
            );
        }
    }
    Ok(result)
}

#[derive(sqlx::FromRow)]
struct Episode {
    subject: String,
    episode: i64,
    active: bool,
    first_seen: i64,
    observations: i64,
    name: String,
    url: String,
}

impl Episode {
    async fn notify(&self, db: &mut SqliteConnection, kind: Kind, now: i64) -> Result<()> {
        let notice = Notice {
            subject: self.subject.clone(),
            episode: self.episode,
            kind,
            name: self.name.clone(),
            url: self.url.clone(),
        };
        enqueue(
            db,
            INFRA,
            &Uuid::new_v4().simple().to_string(),
            &notice,
            now,
        )
        .await?;
        Ok(())
    }

    async fn cancel_pending(&self, db: &mut SqliteConnection, now: i64) -> Result<()> {
        sqlx::query("UPDATE queue SET state='cancelled', completed=? WHERE name='infrastructure-notifications'
            AND json_extract(payload,'$.subject')=? AND json_extract(payload,'$.episode')=? AND state IN ('pending','failed')")
            .bind(now).bind(&self.subject).bind(self.episode).execute(db).await?;
        Ok(())
    }

    async fn announced(&self, db: &mut SqliteConnection) -> Result<Option<String>> {
        Ok(sqlx::query_scalar(
            "SELECT state FROM queue WHERE name='infrastructure-notifications'
            AND json_extract(payload,'$.subject')=? AND json_extract(payload,'$.episode')=?
            AND json_extract(payload,'$.kind') IN ('runner_offline','job_queued')",
        )
        .bind(&self.subject)
        .bind(self.episode)
        .fetch_optional(db)
        .await?)
    }

    async fn resolve(self, db: &mut SqliteConnection, now: i64, kind: Option<Kind>) -> Result<()> {
        sqlx::query("UPDATE infra_episode SET active=0 WHERE subject=?")
            .bind(&self.subject)
            .execute(&mut *db)
            .await?;
        if self.announced(db).await?.as_deref() == Some("completed") {
            if let Some(kind) = kind {
                self.notify(db, kind, now).await?;
            }
        } else {
            self.cancel_pending(db, now).await?;
        }
        Ok(())
    }
}

async fn observe_failure(
    app: &App,
    db: &mut SqliteConnection,
    repository: Option<&str>,
    subject: &str,
    target: Target,
    now: i64,
) -> Result<()> {
    let current = sqlx::query_as::<_, Episode>("SELECT * FROM infra_episode WHERE subject=?")
        .bind(subject)
        .fetch_optional(&mut *db)
        .await?;
    if let Some(previous) = current
        && !previous.active
    {
        // A relapse cancels an unobserved resolution of the previous episode.
        previous.cancel_pending(db, now).await?;
    }
    let episode = sqlx::query_as::<_,Episode>(
        "INSERT INTO infra_episode(subject,repository,episode,active,first_seen,observations,name,url)
         VALUES(?,?,1,1,?,1,?,?) ON CONFLICT(subject) DO UPDATE SET
          episode=episode+1-active,active=1,
          first_seen=CASE WHEN active THEN first_seen ELSE excluded.first_seen END,
          observations=CASE WHEN active THEN observations+1 ELSE 1 END,
          name=excluded.name,url=excluded.url RETURNING *"
    ).bind(subject).bind(repository).bind(now).bind(target.name).bind(target.url)
        .fetch_one(&mut *db).await?;
    if repository.is_none() {
        if episode.observations == app.cfg.offline_checks {
            episode.notify(db, Kind::RunnerOffline, now).await?;
        }
    } else if now - episode.first_seen >= app.cfg.queued_minutes * 60_000
        && episode.announced(db).await?.is_none()
    {
        episode.notify(db, Kind::JobQueued, now).await?;
    }
    Ok(())
}

async fn runner(app: &App, org: &str, id: u64) -> Result<()> {
    let organization = url::form_urlencoded::byte_serialize(org.as_bytes()).collect::<String>();
    let runner = app
        .github
        .get(&format!("orgs/{organization}/actions/runners/{id}"))
        .await?;
    let status = runner["status"].as_str().context("missing runner status")?;
    ensure!(
        matches!(status, "online" | "offline"),
        "invalid runner status"
    );
    let name = runner["name"].as_str().context("missing runner name")?;
    let subject = format!("runner:{org}:{id}");
    let pending = sqlx::query_as(
        "SELECT * FROM queue WHERE name='infrastructure-notifications' AND state IN ('pending','failed')
         AND json_extract(payload,'$.subject')=?"
    ).bind(&subject).fetch_all(&app.db).await?;
    reconcile(app, app.cfg.infra_forum, pending).await?;
    let now = app.now();
    let mut tx = app.db.begin_with("BEGIN IMMEDIATE").await?;
    if status == "offline" {
        let target = Target {
            name: name.into(),
            url: format!(
                "https://github.com/organizations/{organization}/settings/actions/runners"
            ),
        };
        observe_failure(app, &mut tx, None, &subject, target, now).await?;
    } else if let Some(mut episode) =
        sqlx::query_as::<_, Episode>("SELECT * FROM infra_episode WHERE subject=? AND active=1")
            .bind(&subject)
            .fetch_optional(&mut *tx)
            .await?
    {
        episode.name = name.to_owned();
        episode
            .resolve(&mut tx, now, Some(Kind::RunnerOnline))
            .await?;
    }
    tx.commit().await?;
    Ok(())
}

async fn jobs(app: &App, repository: &str) -> Result<()> {
    // Collect every page before interpreting a missing job as resolution.
    let queued = queued_jobs(&app.github, repository).await?;
    let pending = sqlx::query_as(
        "SELECT q.* FROM queue q JOIN infra_episode e ON e.subject=json_extract(q.payload,'$.subject')
         WHERE q.name='infrastructure-notifications' AND q.state IN ('pending','failed') AND e.repository=?"
    ).bind(repository).fetch_all(&app.db).await?;
    reconcile(app, app.cfg.infra_forum, pending).await?;
    let now = app.now();
    let mut tx = app.db.begin_with("BEGIN IMMEDIATE").await?;
    let active =
        sqlx::query_as::<_, Episode>("SELECT * FROM infra_episode WHERE repository=? AND active=1")
            .bind(repository)
            .fetch_all(&mut *tx)
            .await?;
    for old in active {
        if !queued.contains_key(&old.subject) {
            old.resolve(
                &mut tx,
                now,
                app.cfg.notify_resolution.then_some(Kind::JobResolved),
            )
            .await?;
        }
    }
    for (subject, target) in queued {
        observe_failure(app, &mut tx, Some(repository), &subject, target, now).await?;
    }
    tx.commit().await?;
    Ok(())
}

pub async fn monitoring(app: &App) -> Result<()> {
    for (org, id) in &app.cfg.runners {
        if let Err(e) = runner(app, org, *id).await {
            tracing::warn!(org,id,code=%queue::classify(&e).code,"GitHub runner observation failed");
        }
    }
    for repo in &app.cfg.repositories {
        if let Err(e) = jobs(app, repo).await {
            tracing::warn!(repo,code=%queue::classify(&e).code,"GitHub job observation failed");
        }
    }
    for job in queue::due(app, INFRA).await? {
        let outcome = async {
            let notice: Notice = serde_json::from_str(&job.payload)?;
            app.discord
                .post(notice.post(app, &job), None, false)
                .await?;
            Ok(())
        }
        .await;
        queue::finish(app, &job, outcome).await?;
    }
    Ok(())
}
