//! Read only the published Markdown contract. Never touch the CLI or its drafts.
use anyhow::{Context, Result, ensure};
use base64::{Engine, engine::general_purpose::STANDARD};
use chrono::{DateTime, FixedOffset};
use serde::{Deserialize, Serialize};

use crate::github::GitHub;

#[derive(Clone, Copy, PartialEq, Eq, Debug, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub(super) enum Status {
    InProgress,
    Blocked,
    Paused,
    Completed,
    Abandoned,
}

impl Status {
    pub fn active(self) -> bool {
        matches!(self, Self::InProgress | Self::Blocked | Self::Paused)
    }

    pub fn label(self) -> &'static str {
        match self {
            Self::InProgress => "🟡 En cours",
            Self::Blocked => "🔴 Bloquée",
            Self::Paused => "⏸️ En pause",
            Self::Completed => "🟢 Terminée",
            Self::Abandoned => "⚫ Abandonnée",
        }
    }
}

#[derive(Clone, Copy, PartialEq, Eq, Debug, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub(super) enum Kind {
    QuickTask,
    Feature,
    Bugfix,
    Maintenance,
    Documentation,
    Research,
    Other,
}

impl Kind {
    pub fn label(self) -> &'static str {
        match self {
            Self::QuickTask => "Tâche rapide",
            Self::Feature => "Fonctionnalité",
            Self::Bugfix => "Correction",
            Self::Maintenance => "Maintenance",
            Self::Documentation => "Documentation",
            Self::Research => "Recherche",
            Self::Other => "Autre",
        }
    }
}

#[derive(Clone, Debug, Serialize, Deserialize, PartialEq, Eq)]
pub(super) struct Activity {
    pub id: String,
    pub profile: String,
    pub title: String,
    #[serde(rename = "type")]
    pub kind: Kind,
    pub status: Status,
    pub updated_at: DateTime<FixedOffset>,
    #[serde(default)]
    pub sections: Sections,
}

#[derive(Clone, Debug, Default, Serialize, Deserialize, PartialEq, Eq)]
pub(super) struct Sections {
    pub summary: String,
    pub journal: String,
    pub blockers: String,
    pub result: String,
}

fn sections(lines: std::str::Lines<'_>) -> Sections {
    let mut sections = Sections::default();
    let mut current: Option<&mut String> = None;
    for line in lines {
        if let Some(header) = line.strip_prefix("## ") {
            current = match header.trim().to_lowercase().as_str() {
                "résumé" => Some(&mut sections.summary),
                "journal" => Some(&mut sections.journal),
                "blocages et dépendances" => Some(&mut sections.blockers),
                "résultat et vérifications" => Some(&mut sections.result),
                _ => None,
            };
        } else if let Some(s) = &mut current {
            s.push_str(line);
            s.push('\n');
        }
    }
    for field in [
        &mut sections.summary,
        &mut sections.journal,
        &mut sections.blockers,
        &mut sections.result,
    ] {
        *field = field.trim().into();
    }
    sections
}

pub(super) fn parse(path: &str, markdown: &str) -> Result<Activity> {
    let mut lines = markdown.trim_start_matches('\u{feff}').lines();
    ensure!(
        lines.next().map(str::trim) == Some("---"),
        "missing YAML header"
    );
    let mut header = String::new();
    loop {
        let line = lines.next().context("missing YAML end")?;
        if line.trim() == "---" {
            break;
        }
        header.push_str(line);
        header.push('\n');
    }
    // A parse error can contain an excerpt of a private document.
    let mut activity: Activity = serde_yaml_ng::from_str(&header)
        .map_err(|_| anyhow::anyhow!("invalid activity metadata"))?;
    ensure!(
        [&activity.id, &activity.profile, &activity.title]
            .iter()
            .all(|field| !field.trim().is_empty()),
        "empty activity metadata"
    );
    let parts: Vec<_> = path.split('/').collect();
    ensure!(
        matches!(parts.as_slice(), ["activities", year, month, profile, name]
            if year.len() == 4 && year.bytes().all(|c| c.is_ascii_digit())
            && month.len() == 2 && matches!(month.parse::<u8>(), Ok(1..=12))
            && *profile == activity.profile && name.strip_suffix(".md") == Some(activity.id.as_str())),
        "activity path does not match metadata"
    );
    activity.sections = sections(lines);
    Ok(activity)
}

#[derive(Deserialize)]
struct Tree {
    #[serde(default)]
    truncated: bool,
    tree: Vec<Entry>,
}

#[derive(Deserialize)]
struct Entry {
    path: String,
    sha: String,
    #[serde(rename = "type")]
    kind: String,
}

pub(super) async fn load(github: &GitHub, repo: &str, branch: &str) -> Result<Vec<Activity>> {
    let base = format!("repos/{repo}/git");
    let branch = percent_encoding::utf8_percent_encode(branch, percent_encoding::NON_ALPHANUMERIC);
    let mut tree: Tree = serde_json::from_value(
        github
            .get(&format!("{base}/trees/{branch}?recursive=1"))
            .await?,
    )?;
    ensure!(!tree.truncated, "truncated activity tree");
    tree.tree.retain(|entry| {
        entry.kind == "blob"
            && entry.path.starts_with("activities/")
            && entry.path.to_ascii_lowercase().ends_with(".md")
    });
    tree.tree.sort_by(|a, b| a.path.cmp(&b.path));
    let mut activities = Vec::with_capacity(tree.tree.len());
    for entry in tree.tree {
        ensure!(
            !entry.sha.is_empty() && entry.sha.bytes().all(|c| c.is_ascii_hexdigit()),
            "invalid activity blob id"
        );
        let blob = github.get(&format!("{base}/blobs/{}", entry.sha)).await?;
        ensure!(
            blob["encoding"] == "base64",
            "unsupported activity encoding"
        );
        let content = blob["content"]
            .as_str()
            .context("missing activity content")?;
        let bytes = STANDARD.decode(content.split_ascii_whitespace().collect::<String>())?;
        activities.push(parse(&entry.path, std::str::from_utf8(&bytes)?)?);
    }
    Ok(activities)
}
