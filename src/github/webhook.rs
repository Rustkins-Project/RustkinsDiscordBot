use std::collections::BTreeSet;

use anyhow::{Context, Result, ensure};
use axum::{
    Json, Router,
    body::Bytes,
    extract::{DefaultBodyLimit, State},
    http::{HeaderMap, StatusCode, header},
    response::{IntoResponse, Response},
    routing::post,
};
use hmac::{Hmac, Mac};
use serde_json::{Value, json};
use sha2::Sha256;
use uuid::Uuid;

use super::{
    DELIVERIES, RUNS, enqueue,
    pull_requests::Key,
    workflow::{Conclusion, Run},
};
use crate::App;

pub fn router() -> Router<App> {
    Router::new()
        .route("/webhooks/github", post(receive))
        .layer(DefaultBodyLimit::max(1024 * 1024))
}

fn signed(secret: &[u8], headers: &HeaderMap, body: &[u8]) -> bool {
    let Some(signature) = headers
        .get("x-hub-signature-256")
        .and_then(|v| v.to_str().ok())
        .and_then(|v| v.strip_prefix("sha256="))
    else {
        return false;
    };
    let mut bytes = [0u8; 32];
    if hex::decode_to_slice(signature, &mut bytes).is_err() {
        return false;
    }
    let mut mac = Hmac::<Sha256>::new_from_slice(secret).expect("arbitrary HMAC key size");
    mac.update(body);
    mac.verify_slice(&bytes).is_ok()
}

async fn receive(State(app): State<App>, headers: HeaderMap, body: Bytes) -> Response {
    let status = handle(&app, &headers, &body).await;
    // The public webhook uses the original RFC 9110 problem shape, distinct from
    // the private API's application error codes and Bearer challenge.
    let section = match status {
        StatusCode::BAD_REQUEST => "15.5.1",
        StatusCode::UNAUTHORIZED => "15.5.2",
        _ => return status.into_response(),
    };
    (
        status,
        [(
            header::CONTENT_TYPE,
            "application/problem+json; charset=utf-8",
        )],
        Json(json!({
            "type": format!("https://tools.ietf.org/html/rfc9110#section-{section}"),
            "title": status.canonical_reason(),
            "status": status.as_u16(),
            "traceId": Uuid::new_v4(),
        })),
    )
        .into_response()
}

async fn handle(app: &App, headers: &HeaderMap, body: &[u8]) -> StatusCode {
    if !signed(app.cfg.webhook_secret.as_bytes(), headers, body) {
        return StatusCode::UNAUTHORIZED;
    }
    let Some(id) = headers
        .get("x-github-delivery")
        .and_then(|h| h.to_str().ok())
        .and_then(|s| Uuid::parse_str(s).ok())
    else {
        return StatusCode::BAD_REQUEST;
    };
    let event = headers
        .get("x-github-event")
        .and_then(|h| h.to_str().ok())
        .unwrap_or_default();
    let delivery = match parse(event, body, &app.cfg.repositories) {
        Ok(Some(delivery)) => delivery,
        Ok(None) => return StatusCode::NO_CONTENT,
        Err(_) => return StatusCode::BAD_REQUEST,
    };
    match persist(app, id, delivery).await {
        Ok(true) => StatusCode::ACCEPTED,
        Ok(false) => StatusCode::OK,
        Err(e) => {
            tracing::error!(%id, %e, "Failed to commit a GitHub delivery");
            StatusCode::INTERNAL_SERVER_ERROR
        }
    }
}

enum Delivery {
    PullRequests(Vec<Key>),
    Workflow(Run),
}

fn positive(v: &Value) -> Result<i64> {
    v.as_i64().filter(|n| *n > 0).context("invalid id")
}

fn parse(event: &str, body: &[u8], allowed: &[String]) -> Result<Option<Delivery>> {
    if !matches!(
        event,
        "pull_request"
            | "pull_request_review"
            | "pull_request_review_comment"
            | "issue_comment"
            | "check_run"
            | "check_suite"
            | "workflow_run"
    ) {
        return Ok(None);
    }
    let root: Value = serde_json::from_slice(body)?;
    let repository = root["repository"]["full_name"]
        .as_str()
        .context("missing repository")?;
    if !allowed.iter().any(|r| r.eq_ignore_ascii_case(repository)) {
        return Ok(None);
    }
    let repo_id = positive(&root["repository"]["id"])?;
    if event == "workflow_run" {
        if root["action"].as_str().context("missing action")? != "completed" {
            return Ok(None);
        }
        let run = &root["workflow_run"];
        let conclusion = match run
            .get("conclusion")
            .context("missing conclusion")?
            .as_str()
        {
            Some("success") => Conclusion::Success,
            Some("failure") => Conclusion::Failure,
            Some("cancelled") => Conclusion::Cancelled,
            _ => return Ok(None),
        };
        let branch = run["head_branch"].as_str().filter(|b| !b.trim().is_empty());
        let (ref_key, ref_label) =
            if let Some(first) = run["pull_requests"].as_array().and_then(|a| a.first()) {
                let number = positive(&first["number"])?;
                let suffix = branch.map(|s| format!(" · {s}")).unwrap_or_default();
                (format!("pr:{number}"), format!("PR #{number}{suffix}"))
            } else {
                let branch = branch.context("missing ref")?;
                (format!("branch:{branch}"), branch.to_string())
            };
        return Ok(Some(Delivery::Workflow(Run {
            repo_id,
            repository: repository.to_owned(),
            ref_key,
            ref_label,
            conclusion,
            run_id: positive(&run["id"])?,
            workflow_id: positive(&run["workflow_id"])?,
            run_number: positive(&run["run_number"])?,
            attempt: positive(&run["run_attempt"])?,
            name: run
                .get("name")
                .context("missing name")?
                .as_str()
                .unwrap_or("Workflow")
                .into(),
            sha: run["head_sha"].as_str().context("missing sha")?.into(),
            url: run["html_url"].as_str().context("missing url")?.into(),
        })));
    }
    let numbers = match event {
        "issue_comment" => {
            let issue = root["issue"].as_object().context("missing issue")?;
            if !issue.contains_key("pull_request") {
                return Ok(None);
            }
            BTreeSet::from([positive(issue.get("number").context("missing number")?)?])
        }
        "check_run" | "check_suite" => {
            let prs = root[event]["pull_requests"]
                .as_array()
                .context("missing pull_requests")?;
            if prs.is_empty() {
                return Ok(None);
            }
            prs.iter()
                .map(|pr| positive(&pr["number"]))
                .collect::<Result<_>>()?
        }
        _ => BTreeSet::from([positive(&root["pull_request"]["number"])?]),
    };
    ensure!(
        numbers.iter().all(|n| i32::try_from(*n).is_ok()),
        "invalid PR number"
    );
    Ok(Some(Delivery::PullRequests(
        numbers
            .into_iter()
            .map(|number| Key {
                repo_id,
                repository: repository.to_owned(),
                number,
            })
            .collect(),
    )))
}

async fn persist(app: &App, id: Uuid, delivery: Delivery) -> Result<bool> {
    let now = app.now();
    let mut tx = app.db.begin().await?;
    let mut added = false;
    match delivery {
        Delivery::PullRequests(items) => {
            for item in items {
                let key = format!("{id}:{}", item.number);
                added |= enqueue(&mut tx, DELIVERIES, &key, &item, now).await?;
            }
        }
        Delivery::Workflow(run) => {
            added = enqueue(&mut tx, RUNS, &id.to_string(), &run, now).await?
        }
    }
    tx.commit().await?;
    Ok(added)
}
