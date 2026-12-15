use std::{env, time::Duration};

use anyhow::{Context, Result, ensure};
use reqwest::Client;
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};

use super::{
    facts,
    snapshot::Snapshot,
    source::{Activity, Status},
};
use crate::Config;

#[derive(Debug, Serialize, Deserialize, PartialEq, Eq)]
pub(super) struct Summary {
    pub overview: String,
    pub members: Vec<Member>,
}

#[derive(Debug, Serialize, Deserialize, PartialEq, Eq)]
pub(super) struct Member {
    pub profile: String,
    pub sections: [String; 4],
}

fn normalize(value: &str) -> Result<String> {
    let value = value.to_ascii_lowercase();
    let hex = value.strip_prefix("sha256:").unwrap_or(&value);
    ensure!(
        hex.len() == 64 && hex.bytes().all(|b| b.is_ascii_hexdigit()),
        "invalid Ollama SHA-256 digest"
    );
    Ok(hex.to_owned())
}

async fn verify(
    client: &Client,
    url: &str,
    model: &str,
    expected: &str,
    timeout: Duration,
) -> Result<()> {
    let expected = normalize(expected)?;
    let tags: Value = client
        .get(format!("{url}/api/tags"))
        .timeout(timeout)
        .send()
        .await?
        .error_for_status()?
        .json()
        .await?;
    let mut matching = tags["models"]
        .as_array()
        .context("invalid Ollama tags")?
        .iter()
        .filter(|entry| entry["name"] == model || entry["model"] == model);
    let tag = matching.next().context("Ollama model not installed")?;
    ensure!(matching.next().is_none(), "ambiguous Ollama model");
    let actual = normalize(
        tag["digest"]
            .as_str()
            .context("missing Ollama model digest")?,
    )?;
    ensure!(actual == expected, "Ollama model digest mismatch");
    Ok(())
}

pub(super) async fn pull(url: &str, model: &str, expected: &str) -> Result<()> {
    normalize(expected)?;
    ensure!(!model.trim().is_empty(), "empty Ollama model");
    let url = url.trim_end_matches('/');
    let parsed = url::Url::parse(url)?;
    ensure!(
        matches!(parsed.scheme(), "http" | "https") && parsed.host().is_some(),
        "invalid Ollama URL"
    );
    let timeout = Duration::from_secs(1800);
    let client = Client::builder()
        .timeout(timeout)
        .redirect(reqwest::redirect::Policy::none())
        .build()?;
    client
        .post(format!("{url}/api/pull"))
        .json(&json!({"model":model, "stream":false}))
        .send()
        .await?
        .error_for_status()?
        .bytes()
        .await?;
    verify(&client, url, model, expected, timeout).await
}

/// Runs independently of the bot's Discord, GitHub and database configuration.
pub async fn provision() -> Result<()> {
    let url = env::var("OLLAMA_HOST").unwrap_or_else(|_| "http://ollama:11434".into());
    let model = env::var("OLLAMA_MODEL").context("missing OLLAMA_MODEL")?;
    let digest = env::var("OLLAMA_MODEL_DIGEST").context("missing OLLAMA_MODEL_DIGEST")?;
    pull(&url, &model, &digest).await
}

fn request(cfg: &Config, snapshot: &Snapshot, profile: &str, cards: &[&Activity]) -> Result<Value> {
    let window = &snapshot.window;
    let user = format!(
        "Compte rendu du {} au {} pour {} à partir des faits suivants :\n{}",
        window.start.format("%d/%m/%Y à %H:%M"),
        window.end.format("%d/%m/%Y à %H:%M"),
        facts::clean(profile, 100),
        facts::input(window, cards, cfg.max_input)?
    );
    Ok(json!({
        "model": cfg.model,
        "stream": false, "think": false,
        "options": {"temperature": 0.1, "num_predict": cfg.max_output},
        "format": {
            "type":"object",
            "properties": {
                "completed":{"type":"string"}, "in_progress":{"type":"string"},
                "blockers":{"type":"string"}, "attention":{"type":"string"}
            },
            "required":["completed","in_progress","blockers","attention"],
            "additionalProperties": false
        },
        "messages":[
            {"role":"system","content": include_str!("prompt.txt").trim_end()},
            {"role":"user","content":user}
        ]
    }))
}

pub(super) fn parse(reply: &Value, cards: &[&Activity]) -> Result<[String; 4]> {
    let content = reply["message"]["content"]
        .as_str()
        .context("missing Ollama content")?
        .trim();
    let body = if content.starts_with("```") {
        content
            .split_once('\n')
            .and_then(|(_, tail)| tail.rsplit_once("```"))
            .map(|(json, _)| json.trim())
            .context("invalid Ollama code fence")?
    } else {
        content
    };
    ensure!(!body.is_empty(), "empty Ollama summary");
    let summary: Value = serde_json::from_str(body).context("unreadable Ollama summary")?;
    ensure!(summary.is_object(), "invalid Ollama summary");
    let field = |key: &str, statuses: &[Status]| {
        facts::resolve(summary[key].as_str().unwrap_or_default(), cards, statuses)
    };
    Ok([
        field("completed", &[Status::Completed]),
        field("in_progress", &[Status::InProgress]),
        field("blockers", &[Status::Blocked]),
        field("attention", &[Status::Paused, Status::Abandoned]),
    ])
}

pub(super) async fn generate(
    client: &Client,
    cfg: &Config,
    snapshot: &Snapshot,
) -> Result<Summary> {
    let timeout = Duration::from_secs(cfg.timeout_seconds);
    let recent: Vec<_> = snapshot
        .activities
        .iter()
        .filter(|card| snapshot.window.includes(card))
        .collect();
    if !recent.is_empty() {
        verify(client, &cfg.ollama_url, &cfg.model, &cfg.digest, timeout).await?;
    }
    let mut members = Vec::new();
    let mut updated = 0;
    for profile in &snapshot.profiles {
        let cards: Vec<_> = recent
            .iter()
            .copied()
            .filter(|a| a.profile.to_lowercase() == profile.to_lowercase())
            .collect();
        let sections = if cards.is_empty() {
            Default::default()
        } else {
            updated += 1;
            let response = client
                .post(format!("{}/api/chat", cfg.ollama_url))
                .timeout(timeout)
                .json(&request(cfg, snapshot, profile, &cards)?)
                .send()
                .await?
                .error_for_status()?;
            parse(&response.json().await?, &cards)?
        };
        members.push(Member {
            profile: profile.clone(),
            sections,
        });
    }
    let overview = if recent.is_empty() {
        "Aucune fiche mise à jour pendant cette période.".into()
    } else {
        let test = if recent.iter().all(|card| card.fictional()) {
            "Jeu de test fictif. "
        } else {
            ""
        };
        format!(
            "{test}{} fiches mises à jour pendant cette période pour {updated} personnes.",
            recent.len()
        )
    };
    Ok(Summary { overview, members })
}
