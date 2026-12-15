//! Narrow, bounded projection shared by the model input and the local fallback.
use std::{collections::HashSet, sync::LazyLock};

use super::{
    snapshot::Window,
    source::{Activity, Status},
};
use crate::discord::text::{truncate, units};
use anyhow::{Result, ensure};
use regex::Regex;
use serde_json::json;

pub(super) fn clean(value: &str, max: usize) -> String {
    if max == 0 {
        return String::new();
    }
    let normalized = value.split_whitespace().collect::<Vec<_>>().join(" ");
    if units(&normalized) <= max {
        normalized
    } else {
        format!("{}…", truncate(&normalized, max).trim_end())
    }
}

fn fact(value: &str) -> String {
    static PREFIX: LazyLock<Regex> = LazyLock::new(|| {
        Regex::new(
        "(?i)^(Scénario fictif Rustkins|Résultat simulé|Résultat attendu dans ce scénario|Blocage simulé|Pause simulée|Piste simulée abandonnée) :"
    ).unwrap()
    });
    static SUFFIX: LazyLock<Regex> = LazyLock::new(|| {
        Regex::new(
        "(?i)Référence :|Aucun travail réel|Aucun livrable ni test réel|Aucun blocage réel|Aucune décision réelle|La reprise n'est pas planifiée[.]"
    ).unwrap()
    });
    let text = PREFIX.replace(value.trim(), "");
    let content = SUFFIX.split(&text).next().unwrap_or_default();
    clean(content.trim().trim_end_matches(['.', ';', ' ']), 180)
}

impl Activity {
    pub fn fictional(&self) -> bool {
        self.title
            .get(..6)
            .is_some_and(|s| s.eq_ignore_ascii_case("[TEST]"))
    }

    fn context(&self) -> String {
        static VERIFICATION: LazyLock<Regex> =
            LazyLock::new(|| Regex::new("(?i)Vérification envisagée :").unwrap());
        let sections = &self.sections;
        let check = VERIFICATION
            .find_iter(&sections.journal)
            .last()
            .and_then(|hit| sections.journal[hit.end()..].lines().next())
            .unwrap_or_default();
        let data = [
            ("Objectif", fact(&sections.summary)),
            ("Vérification envisagée", fact(check)),
            ("Difficulté", fact(&sections.blockers)),
            ("Résultat déclaré", fact(&sections.result)),
        ];
        let order = match self.status {
            Status::Completed | Status::Abandoned => [3, 0, 1, 2],
            Status::Blocked | Status::Paused => [2, 0, 1, 3],
            Status::InProgress => [0, 1, 3, 2],
        };
        order
            .into_iter()
            .filter_map(|i| {
                let (label, value) = &data[i];
                (!value.is_empty()).then(|| format!("{label} : {value}"))
            })
            .collect::<Vec<_>>()
            .join(" ; ")
    }

    fn example(&self) -> String {
        let sections = &self.sections;
        let subject = match self.status {
            Status::Completed | Status::Abandoned => &sections.result,
            Status::Blocked | Status::Paused => &sections.blockers,
            Status::InProgress => &sections.summary,
        };
        [subject, &sections.summary, &self.title]
            .into_iter()
            .map(|s| fact(s))
            .find(|s| !s.is_empty())
            .unwrap_or_default()
    }
}

// One common context limit keeps the last card represented even with a small
// budget. Count the serialized text just like .NET (UTF-16 code units).
pub(super) fn input(window: &Window, activities: &[&Activity], budget: usize) -> Result<String> {
    let projections: Vec<_> = activities
        .iter()
        .map(|a| (clean(&a.title, 300), a.status, a.context()))
        .collect();
    let serialize = |limit| {
        let cards = projections.iter().enumerate().map(|(i, (title, status, context))| {
            json!({"Number": i+1, "Title": title, "Status": status, "Context": clean(context, limit)})
        }).collect::<Vec<_>>();
        json!({"WindowStart": window.start, "WindowEnd": window.end, "Activities": cards})
            .to_string()
    };
    let mut best = serialize(0);
    ensure!(
        units(&best) <= budget,
        "activity summary input cannot fit all cards"
    );
    let (mut lower, mut upper) = (0usize, 1200usize);
    while lower < upper {
        let middle = (lower + upper).div_ceil(2);
        let candidate = serialize(middle);
        if units(&candidate) <= budget {
            best = candidate;
            lower = middle;
        } else {
            upper = middle - 1;
        }
    }
    Ok(best)
}

fn themes(cards: &[&Activity]) -> String {
    const THEMES: [(&str, &[&str]); 5] = [
        (
            "la définition et la validation des pipelines",
            &["yaml", "variables", "needs", "run_if", "pipelineversion"],
        ),
        (
            "l'exécution des jobs",
            &["worker", "conteneur", "checkout", "steps", "jobrun"],
        ),
        (
            "le suivi des exécutions",
            &["logs", "sse", "rustfs", "artifact"],
        ),
        (
            "l'ordonnancement et la messagerie",
            &["rabbitmq", "outbox", "dispatch", "scheduler"],
        ),
        (
            "la création et le lancement des projets",
            &["projet", "dépôt", "déclenchement", "interface", "api"],
        ),
    ];
    let subjects: Vec<_> = cards
        .iter()
        .map(|c| format!("{} {}", c.title, c.sections.summary).to_lowercase())
        .collect();
    let mut scores: Vec<_> = THEMES
        .into_iter()
        .filter_map(|(label, words)| {
            let score = subjects
                .iter()
                .filter(|s| words.iter().any(|word| s.contains(word)))
                .count();
            (score > 0).then_some((std::cmp::Reverse(score), label))
        })
        .collect();
    scores.sort_by_key(|s| s.0);
    if scores.is_empty() {
        "leurs objectifs déclarés".into()
    } else {
        scores
            .iter()
            .take(2)
            .map(|s| s.1)
            .collect::<Vec<_>>()
            .join(" et ")
    }
}

fn lowercase_first_word(value: String) -> String {
    let mut chars = value.chars();
    if let Some(first) = chars.next()
        && first.is_uppercase()
        && chars.clone().next().is_some_and(char::is_lowercase)
    {
        return format!("{}{}", first.to_lowercase(), chars.as_str());
    }
    value
}

fn fallback(cards: &[&Activity], status: Status) -> String {
    let n = cards.len();
    let label = if cards.iter().all(|c| c.fictional()) {
        " de test"
    } else {
        ""
    };
    let mut seen = HashSet::new();
    let examples = cards
        .iter()
        .map(|c| c.example())
        .filter(|s| !s.is_empty() && seen.insert(s.to_lowercase()))
        .take(2)
        .map(lowercase_first_word)
        .collect::<Vec<_>>()
        .join(" et ");
    let text = match (status, n) {
        (Status::Completed, 1) => format!(
            "Un travail{label} terminé porte sur {}. Le résultat consigné concerne {examples}.",
            themes(cards)
        ),
        (Status::Completed, _) => format!(
            "{n} travaux{label} terminés portent sur {}. Les résultats consignés comprennent {examples}.",
            themes(cards)
        ),
        (Status::InProgress, 1) => format!(
            "Un sujet{label} en cours porte sur {}. Le point déclaré concerne {examples}.",
            themes(cards)
        ),
        (Status::InProgress, _) => format!(
            "{n} sujets{label} en cours portent sur {}. Parmi les points déclarés figurent {examples}.",
            themes(cards)
        ),
        (Status::Blocked, 1) => {
            format!("Un sujet{label} reste bloqué. L'arbitrage attendu concerne {examples}.")
        }
        (Status::Blocked, _) => format!(
            "{n} sujets{label} restent bloqués. Les arbitrages attendus concernent {examples}."
        ),
        (_, 1) => {
            format!("Un point{label} demande un suivi. Le sujet signalé concerne {examples}.")
        }
        _ => format!(
            "{n} points{label} demandent un suivi. Les sujets signalés concernent {examples}."
        ),
    };
    clean(&text, 700)
}

pub(super) fn resolve(value: &str, activities: &[&Activity], statuses: &[Status]) -> String {
    let cards: Vec<_> = activities
        .iter()
        .copied()
        .filter(|a| statuses.contains(&a.status))
        .collect();
    if cards.is_empty() {
        return String::new();
    }
    let detail = clean(value, 700);
    let normalized = detail.to_lowercase();
    if units(&detail) >= 30
        && !detail.starts_with(':')
        && !["http", "objet json", "consignes"]
            .iter()
            .any(|t| normalized.contains(t))
    {
        let facts = cards
            .iter()
            .map(|c| c.context())
            .collect::<Vec<_>>()
            .join(" ")
            .to_lowercase();
        let words = normalized
            .split([' ', ',', '.', ';', ':', '!', '?', '\'', '’'])
            .filter(|s| units(s) >= 5 && facts.contains(s))
            .collect::<HashSet<_>>();
        if words.len() >= 3 {
            return detail;
        }
    }
    fallback(&cards, statuses[0])
}
