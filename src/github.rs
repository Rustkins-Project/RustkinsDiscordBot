//! GitHub App, signed deliveries and durable workers.
mod client;
mod infrastructure;
mod pull_requests;
mod webhook;
mod workflow;

#[cfg(test)]
mod tests;

pub use client::GitHub;
pub use infrastructure::monitoring;
pub use pull_requests::pull_requests;
pub use webhook::router;
pub use workflow::workflows;

use crate::{
    App,
    queue::{self, Job},
};
use anyhow::{Result, ensure};
use serde::Serialize;

const DELIVERIES: &str = "pull-request-deliveries";
const REMINDERS: &str = "pull-request-reminders";
const RUNS: &str = "workflow-deliveries";
const CI: &str = "workflow-notifications";
const INFRA: &str = "infrastructure-notifications";

fn repo_path(repository: &str) -> Result<String> {
    ensure!(
        repository.split('/').count() == 2
            && repository
                .split('/')
                .all(|part| !matches!(part, "" | "." | "..")
                    && part
                        .bytes()
                        .all(|c| c.is_ascii_alphanumeric() || b"-_.".contains(&c))),
        "invalid GitHub repository"
    );
    Ok(format!("repos/{repository}"))
}

async fn enqueue(
    db: &mut sqlx::SqliteConnection,
    name: &str,
    id: &str,
    data: &impl Serialize,
    now: i64,
) -> Result<bool> {
    queue::enqueue(db, name, id, &serde_json::to_value(data)?, now).await
}

fn marker(name: &str, id: &str) -> String {
    let kind = if name == INFRA { "infra" } else { "ci" };
    format!("[rustkins-{kind}:{id}]")
}

// Resolve an ambiguous Discord response before an opposite event can cancel its
// local notification. Never hold the write lock while reading Discord history.
async fn reconcile(app: &App, forum: u64, pending: Vec<Job>) -> Result<()> {
    for job in pending {
        let marker = marker(&job.name, &job.id);
        if app
            .discord
            .find(forum, &marker, job.created)
            .await?
            .is_some()
        {
            queue::finish(app, &job, Ok(())).await?;
        }
    }
    Ok(())
}
