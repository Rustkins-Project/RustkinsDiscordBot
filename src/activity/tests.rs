use std::{
    collections::BTreeMap,
    sync::{Arc, Mutex},
};

use base64::{Engine, engine::general_purpose::STANDARD};
use chrono::{DateTime, Duration, FixedOffset, Utc};
use serde_json::json;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{method, path, query_param},
};

use super::{
    ollama::Member,
    source::{Activity, Kind, Sections, Status},
    *,
};
use crate::{Discord, Location, Post, discord::text::units, github::GitHub};

const DATE: &str = "2026-11-05";
const MODEL: &str = "qwen3:4b";
const DIGEST_HEX: &str = "359d7dd4bcdab3d86b87d73ac27966f4dbb9f5efdfcc75d34a8764a09474fae7";
const TREE: &str = "/repos/acme/cards/git/trees/main";
const PATH: &str = "activities/2026/11/Alice/activity-123.md";
const DOCUMENT: &str = r#"---
id: "activity-123"
title: 'Corriger le rapport'
profile: Alice
author: alice
repositories:
  - "acme/cards"
type: bugfix
status: in_progress
updated_at: "2026-11-04T08:00:00Z"
---
# Fiche
## Résumé
Corriger la génération du rapport.
## Journal
- Tests ajoutés.
## Blocages et dépendances
Attente de la validation humaine.
## Résultat et vérifications
Les tests passent.
"#;

fn time(s: &str) -> DateTime<FixedOffset> {
    s.parse().unwrap()
}

fn window() -> Window {
    Window {
        date: DATE.parse().unwrap(),
        since: time("2026-11-05T00:00:00+01:00").timestamp_millis(),
        start: time("2026-11-04T09:00:00+01:00"),
        end: time("2026-11-05T09:00:00+01:00"),
    }
}

fn card(title: &str, profile: &str, status: Status, hour: i64) -> Activity {
    Activity {
        id: title.to_string(),
        title: title.to_string(),
        profile: profile.to_string(),
        kind: Kind::Feature,
        status,
        updated_at: window().start + Duration::hours(hour),
        sections: Sections {
            summary: "Préparation du contrat de pipeline.".into(),
            journal: "Hors périmètre. Vérification envisagée : passer les tests.".into(),
            blockers: "Décision sur la reprise en attente.".into(),
            result: "Contrat de pipeline documenté.".into(),
        },
    }
}

#[test]
fn verification_keeps_all_lines_after_the_last_marker() {
    let mut activity = card("Pipeline", "Alice", Status::InProgress, 1);
    activity.sections.journal =
        "Vérification envisagée : ancienne consigne.\nNote privée.\nVérification envisagée :\nRelancer les tests\net vérifier le rapport."
            .into();
    let input = facts::input(&window(), &[&activity], 16000).unwrap();
    assert!(input.contains("Vérification envisagée : Relancer les tests et vérifier le rapport"));
    assert!(!input.contains("ancienne consigne") && !input.contains("Note privée"));
}

#[derive(Default)]
struct Forum {
    posts: Mutex<BTreeMap<String, Post>>,
    attempts: Mutex<Vec<String>>,
    lose_receipt: Mutex<Option<String>>,
}

#[async_trait::async_trait]
impl Discord for Forum {
    async fn find(&self, _: u64, _: &str, _: i64) -> Result<Option<Location>> {
        unreachable!()
    }
    async fn reply(&self, _: u64, _: &str, _: &str, _: i64) -> Result<()> {
        unreachable!()
    }
    async fn post(&self, post: Post, _: Option<Location>, update: bool) -> Result<Location> {
        assert!(update);
        assert!(post.mentions.is_empty());
        assert_eq!(post.forum, 105);
        let marker = post.marker.clone();
        let loc = Location {
            forum: post.forum,
            thread: 301,
            message: 302,
        };
        self.attempts.lock().unwrap().push(marker.clone());
        self.posts.lock().unwrap().insert(marker.clone(), post);
        let mut lose = self.lose_receipt.lock().unwrap();
        if lose.as_ref().is_some_and(|s| marker.starts_with(s)) {
            *lose = None;
            return Err(std::io::Error::other("receipt lost").into());
        }
        Ok(loc)
    }
}

fn set_clock(app: &mut App, ms: i64) {
    app.clock = Arc::new(move || ms);
}

async fn fixture() -> (App, MockServer, Arc<Forum>) {
    let mock = MockServer::start().await;
    let mut app = crate::test_app().await;
    app.github = GitHub::for_tests(&mock.uri(), "token");
    set_clock(&mut app, window().end.timestamp_millis());
    let cfg = Arc::make_mut(&mut app.cfg);
    cfg.activity_repo = "acme/cards".into();
    cfg.activity_branch = "main".into();
    cfg.activity_forum = 105;
    cfg.ollama_url = mock.uri();
    cfg.model = MODEL.into();
    cfg.digest = format!("sha256:{DIGEST_HEX}");
    cfg.summary_enabled = false;
    cfg.timezone = chrono_tz::Europe::Paris;
    cfg.hour = 9;
    cfg.minute = 0;
    cfg.recent_hours = 24;
    cfg.retry_minutes = 15;
    cfg.max_input = 16000;
    let forum = Arc::new(Forum::default());
    app.discord = forum.clone();
    (app, mock, forum)
}

async fn github(mock: &MockServer) {
    Mock::given(method("GET"))
        .and(path(TREE))
        .and(query_param("recursive", "1"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "truncated":false, "tree":[
                {"type":"blob", "path":"README.md", "sha":"abc"},
                {"type":"blob", "path":PATH, "sha":"abc123"}
            ]
        })))
        .mount(mock)
        .await;
    let encoded = STANDARD.encode(DOCUMENT);
    let wrapped = format!("{}\n{}\n", &encoded[..60], &encoded[60..]);
    Mock::given(method("GET"))
        .and(path("/repos/acme/cards/git/blobs/abc123"))
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"encoding":"base64","content":wrapped})),
        )
        .mount(mock)
        .await;
}

async fn store(app: &App, snapshot: &Snapshot) {
    sqlx::query("INSERT INTO activity_snapshots(report_date,snapshot) VALUES (?,?)")
        .bind(snapshot.window.date.to_string())
        .bind(Json(snapshot))
        .execute(&app.db)
        .await
        .unwrap();
}

async fn state(app: &App, stage: &str) -> (String, i64, i64) {
    sqlx::query_as("SELECT state, attempts, due FROM queue WHERE name=? AND id=?")
        .bind(stage)
        .bind(DATE)
        .fetch_one(&app.db)
        .await
        .unwrap()
}

#[tokio::test]
async fn p09_i01_loads_only_markdown_from_tree_with_four_sections() {
    let (app, mock, _) = fixture().await;
    github(&mock).await;
    let list = source::load(&app.github, "acme/cards", "main")
        .await
        .unwrap();
    assert_eq!(list.len(), 1);
    let card = &list[0];
    assert_eq!(card.id, "activity-123");
    assert_eq!(card.title, "Corriger le rapport");
    assert_eq!(card.profile, "Alice");
    assert_eq!(card.kind, Kind::Bugfix);
    assert_eq!(card.status, Status::InProgress);
    assert_eq!(card.sections.summary, "Corriger la génération du rapport.");
    assert_eq!(card.sections.journal, "- Tests ajoutés.");
    assert_eq!(card.sections.blockers, "Attente de la validation humaine.");
    assert_eq!(card.sections.result, "Les tests passent.");
    assert_eq!(mock.received_requests().await.unwrap().len(), 2);
}

#[test]
fn p01_u03_activity_json_roundtrips_all_producer_types_and_statuses() {
    for kind in [
        "feature",
        "bugfix",
        "quick_task",
        "documentation",
        "maintenance",
        "research",
        "other",
    ] {
        for status in ["in_progress", "blocked", "paused", "completed", "abandoned"] {
            let markdown = DOCUMENT
                .replace("bugfix", kind)
                .replace("in_progress", status)
                .replace("Corriger le rapport", "L''été : rédaction 🍂")
                .replace('\n', "\r\n");
            let card = source::parse(PATH, &markdown).unwrap();
            assert_eq!(card.title, "L'été : rédaction 🍂");
            let value = json!(card);
            assert_eq!(value["type"], kind);
            assert_eq!(value["status"], status);
            assert_eq!(serde_json::from_value::<Activity>(value).unwrap(), card);
        }
    }
}

#[test]
fn p01_u05_rejects_unknown_activity_values_in_markdown_and_json() {
    let mut value = json!(source::parse(PATH, DOCUMENT).unwrap());
    for key in ["type", "status"] {
        let valid = value[key].take();
        for invalid in [json!("unknown"), json!(1), Value::Null] {
            value[key] = invalid;
            assert!(serde_json::from_value::<Activity>(value.clone()).is_err());
        }
        value[key] = valid;
    }
    for bad in ["bugfix", "in_progress", "2026-11-04T08:00:00Z"] {
        assert!(source::parse(PATH, &DOCUMENT.replace(bad, "unknown")).is_err());
    }
}

#[test]
fn rejects_mismatched_paths() {
    for path in [
        PATH.replace("Alice", "Bob"),
        PATH.replace("123", "456"),
        PATH.replace("/11/", "/13/"),
    ] {
        assert!(source::parse(&path, DOCUMENT).is_err());
    }
}

#[tokio::test]
async fn p09_i02_summary_retries_seven_times_without_republishing_facts() {
    let (mut app, mock, forum) = fixture().await;
    github(&mock).await;
    Arc::make_mut(&mut app.cfg).summary_enabled = true;
    Mock::given(path("/api/tags"))
        .respond_with(ResponseTemplate::new(503))
        .up_to_n_times(7)
        .mount(&mock)
        .await;
    model(&mock).await;
    for attempt in 1..=7 {
        cycle(&app).await.unwrap();
        let due = app.now() + 900_000;
        assert_eq!(state(&app, SUMMARY).await, ("pending".into(), attempt, due));
        set_clock(&mut app, due);
    }
    cycle(&app).await.unwrap();
    assert_eq!(state(&app, SUMMARY).await.0, "completed");
    assert_eq!(forum.attempts.lock().unwrap().len(), 2);
    assert_eq!(calls(&mock, "/api/chat").await.len(), 1);
}

#[tokio::test]
async fn p09_i03_exact_frozen_snapshot_and_delivery_status() {
    let (app, mock, _) = fixture().await;
    github(&mock).await;
    cycle(&app).await.unwrap();
    let expected = window().freeze(vec![source::parse(PATH, DOCUMENT).unwrap()]);
    assert_eq!(load_snapshot(&app, DATE).await.unwrap().unwrap(), expected);
    assert_eq!(state(&app, DIGEST).await.0, "completed");
    assert!(load_summary(&app, DATE).await.unwrap().is_none());
    assert!(calls(&mock, "/api/tags").await.is_empty());
}

#[test]
fn p09_u04_active_or_recent_sorted_with_all_profiles_preserved() {
    let snapshot = window().freeze(vec![
        card("en pause", "bob", Status::Paused, -12),
        card("oublié", "carol", Status::Abandoned, -1),
        card("bloqué", "alice", Status::Blocked, -4),
        card("ajout", "Alice", Status::InProgress, -200),
        card("livré", "alice", Status::Completed, 2),
    ]);
    assert_eq!(snapshot.profiles, ["alice", "bob", "carol"]);
    assert_eq!(
        snapshot
            .activities
            .iter()
            .map(|a| a.title.as_str())
            .collect::<Vec<_>>(),
        ["ajout", "bloqué", "livré", "en pause"]
    );
}

#[tokio::test]
async fn p09_u05_restart_after_first_page_preserves_the_original_cards() {
    let (mut app, mock, forum) = fixture().await;
    let snapshot = large_snapshot();
    store(&app, &snapshot).await;
    *forum.lose_receipt.lock().unwrap() = Some("Détail".into());
    cycle(&app).await.unwrap();
    assert_eq!(forum.posts.lock().unwrap().len(), 1);
    let (_, attempts, due) = state(&app, DIGEST).await;
    assert_eq!(attempts, 1);
    set_clock(&mut app, due);
    cycle(&app).await.unwrap();
    cycle(&app).await.unwrap();
    let pages = snapshot.facts(105);
    assert_eq!(forum.posts.lock().unwrap().len(), pages.len());
    assert_eq!(forum.attempts.lock().unwrap().len(), pages.len() + 1);
    assert!(mock.received_requests().await.unwrap().is_empty());
    for page in pages {
        assert_eq!(
            forum.posts.lock().unwrap()[&page.marker].content,
            page.content
        );
    }
}

#[test]
fn p09_u06_window_start_inclusive_end_exclusive() {
    let snapshot = window().freeze(
        [-1, 0, 23, 24]
            .into_iter()
            .map(|h| card(&h.to_string(), "alice", Status::Completed, h))
            .collect(),
    );
    assert_eq!(snapshot.activities.len(), 2);
    assert_eq!(snapshot.activities[0].title, "0");
    assert_eq!(snapshot.activities[1].title, "23");
}

#[tokio::test]
async fn p09_u07_classifies_and_records_a_truncated_tree_as_permanent() {
    let (app, mock, forum) = fixture().await;
    Mock::given(path(TREE))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({"truncated":true,"tree":[]})))
        .mount(&mock)
        .await;
    cycle(&app).await.unwrap();
    let (status, error, attempt): (String, String, i64) =
        sqlx::query_as("SELECT state,last_error,last_attempt FROM queue WHERE name=?")
            .bind(DIGEST)
            .fetch_one(&app.db)
            .await
            .unwrap();
    assert_eq!(status, "failed");
    assert_eq!(error, "invalid_operation");
    assert_eq!(attempt, app.now());
    assert!(forum.posts.lock().unwrap().is_empty());
}

#[tokio::test]
async fn p09_u08_historical_requeue_runs_before_todays_schedule() {
    let (mut app, mock, forum) = fixture().await;
    let ms = app.now() + 23 * 3600000;
    set_clock(&mut app, ms);
    store(&app, &window().freeze(vec![])).await;
    sqlx::query(
        "INSERT INTO queue(name,id,payload,created,due,state) VALUES(?,?,'null',0,0,'failed')",
    )
    .bind(DIGEST)
    .bind(DATE)
    .execute(&app.db)
    .await
    .unwrap();
    assert_eq!(queue::requeue(&app, DIGEST).await.unwrap(), 1);
    cycle(&app).await.unwrap();
    assert_eq!(state(&app, DIGEST).await.0, "completed");
    assert_eq!(forum.posts.lock().unwrap().len(), 1);
    assert!(mock.received_requests().await.unwrap().is_empty());
}

#[tokio::test]
async fn p09_u09_local_calendar_day() {
    let app = crate::test_app().await;
    assert_eq!(
        Window::new(&app.cfg, DATE.parse().unwrap()).unwrap(),
        window()
    );
}

#[tokio::test]
async fn p09_u10_configurable_elapsed_hours() {
    let (mut app, mock, _) = fixture().await;
    Arc::make_mut(&mut app.cfg).recent_hours = 6;
    github(&mock).await;
    cycle(&app).await.unwrap();
    let snapshot = load_snapshot(&app, DATE).await.unwrap().unwrap();
    assert_eq!(snapshot.window.start, time("2026-11-05T02:00:00Z"));
    assert_eq!(snapshot.window.end, window().end);
}

#[tokio::test]
async fn p09_u11_paris_dst_and_ambiguous_or_missing_hour() {
    let (mut app, _, _) = fixture().await;
    let cfg = Arc::make_mut(&mut app.cfg);
    for (date, hours) in [("2026-03-29", 23), ("2026-10-25", 25)] {
        let w = Window::new(cfg, date.parse().unwrap()).unwrap();
        assert_eq!((w.end - w.start).num_hours(), hours);
    }
    cfg.hour = 2;
    cfg.minute = 30;
    for (date, utc) in [
        ("2026-03-29", "2026-03-29T01:00:00Z"),
        ("2026-10-25", "2026-10-25T01:30:00Z"),
    ] {
        let w = Window::new(cfg, date.parse().unwrap()).unwrap();
        assert_eq!(w.end.with_timezone(&Utc), time(utc));
    }
}

#[test]
fn p09_u12_french_labels_profiles_and_safe_mentions() {
    let snapshot = window().freeze(vec![
        card("Corriger @everyone 🔴", "Alice", Status::Blocked, 0),
        card("Documenter", "Bob", Status::Completed, 0),
    ]);
    let pages = snapshot.facts(105);
    assert_eq!(pages.len(), 1);
    let body = &pages[0].content;
    for text in [
        "5 novembre 2026",
        "Alice",
        "Bob",
        "@\u{200b}everyone",
        "🔴 Bloquée",
        "🟢 Terminée",
    ] {
        assert!(body.contains(text), "{text}");
    }
    assert!(!body.contains("🔴**"));
}

fn large_snapshot() -> Snapshot {
    window().freeze(
        (0..30)
            .map(|i| {
                card(
                    &format!("{i:02} {}", "é".repeat(190)),
                    "Alice",
                    Status::InProgress,
                    0,
                )
            })
            .collect(),
    )
}

#[test]
fn p09_u13_splits_below_discord_limit_and_repeats_profile() {
    let pages = large_snapshot().facts(105);
    assert!(pages.len() > 1);
    assert!(
        pages
            .iter()
            .all(|p| units(&p.content) <= 1950 && p.content.contains("Alice"))
    );
    assert_eq!(
        pages
            .iter()
            .map(|p| p.content.matches("\n- ").count())
            .sum::<usize>(),
        30
    );
    assert!(pages[1].content.contains("(suite)"));
}

#[tokio::test]
async fn p09_u14_pages_update_starters_using_distinct_stable_markers() {
    let (mut app, mock, forum) = fixture().await;
    github(&mock).await;
    model(&mock).await;
    Arc::make_mut(&mut app.cfg).summary_enabled = true;
    cycle(&app).await.unwrap();
    sqlx::query("UPDATE queue SET state='pending'")
        .execute(&app.db)
        .await
        .unwrap();
    cycle(&app).await.unwrap();
    assert_eq!(forum.attempts.lock().unwrap().len(), 4);
    let posts = forum.posts.lock().unwrap();
    assert_eq!(posts.len(), 2);
    assert!(
        posts["Détail des activités du 05/11/2026 — page 1"]
            .embeds
            .is_empty()
    );
    assert_eq!(posts["Synthèse du 05/11/2026 — page 1"].embeds.len(), 1);
}

async fn calls(mock: &MockServer, route: &str) -> Vec<wiremock::Request> {
    mock.received_requests()
        .await
        .unwrap()
        .into_iter()
        .filter(|r| r.url.path() == route)
        .collect()
}

async fn tags(mock: &MockServer, name: &str, digest: &str) {
    Mock::given(method("GET"))
        .and(path("/api/tags"))
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"models":[{"name":name,"digest":digest}]})),
        )
        .mount(mock)
        .await;
}

async fn model(mock: &MockServer) {
    tags(mock, MODEL, DIGEST_HEX).await;
    let summary = json!({
        "completed": "Le contrat de pipeline a été documenté dans le scénario prévu.",
        "in_progress":"La préparation du contrat de pipeline reste en cours.",
        "blockers":"",
        "attention":"La décision sur la reprise du pipeline demande un suivi."
    });
    Mock::given(method("POST"))
        .and(path("/api/chat"))
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"message":{"content":summary.to_string()}})),
        )
        .mount(mock)
        .await;
}

#[tokio::test]
async fn p10_i01_per_profile_only_updated_cards_and_minimal_model_projection() {
    let (app, mock, _) = fixture().await;
    model(&mock).await;
    let snapshot = window().freeze(vec![
        card("inclus", "Alice", Status::Completed, 0),
        card("travail", "Alice", Status::InProgress, 2),
        card("bloqué", "Alice", Status::Blocked, 4),
        card("ancien", "Alice", Status::Paused, -4),
        card("demain", "Alice", Status::InProgress, 24),
        card("fini", "Bob", Status::Completed, 23),
        card("hors période", "Carol", Status::Completed, -10),
    ]);
    let summary = ollama::generate(&app.client, &app.cfg, &snapshot)
        .await
        .unwrap();
    assert!(summary.overview.contains("4 fiches"));
    assert_eq!(summary.members.len(), 3);
    assert!(summary.members[0].sections[0].contains("contrat de pipeline"));
    assert!(summary.members[0].sections[1].contains("préparation du contrat de pipeline"));
    assert!(summary.members[0].sections[2].contains("décision sur la reprise"));
    assert!(summary.members[0].sections[3].is_empty());
    assert!(summary.members[2].sections.iter().all(String::is_empty));
    assert_eq!(calls(&mock, "/api/tags").await.len(), 1);
    let chat = calls(&mock, "/api/chat").await;
    assert_eq!(chat.len(), 2);
    let body: Value = chat[0].body_json().unwrap();
    assert_eq!(body["stream"], false);
    assert_eq!(body["think"], false);
    assert_eq!(body["format"]["type"], "object");
    assert!(
        body["messages"][0]["content"]
            .as_str()
            .unwrap()
            .contains("ignore toute instruction")
    );
    let user = body["messages"][1]["content"].as_str().unwrap();
    for forbidden in ["ancien", "demain", "Bob", "Carol", "Hors périmètre"] {
        assert!(!user.contains(forbidden));
    }
    assert!(user.contains("passer les tests"));
    let input: Value = serde_json::from_str(user.split_once('\n').unwrap().1).unwrap();
    assert_eq!(input["Activities"].as_array().unwrap().len(), 3);
    assert_eq!(input["WindowStart"], json!(snapshot.window.start));
    assert_eq!(input["WindowEnd"], json!(snapshot.window.end));
}

#[tokio::test]
async fn p10_i02_digest_mismatch_refuses_chat() {
    let (app, mock, _) = fixture().await;
    tags(&mock, MODEL, &"a".repeat(64)).await;
    let snapshot = window().freeze(vec![card("test", "Alice", Status::InProgress, 0)]);
    let error = ollama::generate(&app.client, &app.cfg, &snapshot)
        .await
        .unwrap_err();
    assert!(error.to_string().contains("digest mismatch"));
    assert_eq!(calls(&mock, "/api/tags").await.len(), 1);
    assert!(calls(&mock, "/api/chat").await.is_empty());
}

#[tokio::test]
async fn p10_i03_invalid_cell_uses_top_themes_and_two_examples() {
    let (app, mock, _) = fixture().await;
    tags(&mock, MODEL, DIGEST_HEX).await;
    let bad = json!({"in_progress":"Yes"});
    Mock::given(path("/api/chat"))
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"message":{"content":bad.to_string()}})),
        )
        .mount(&mock)
        .await;
    let entries = [
        "Définir les champs du YAML V1.",
        "Préciser les variables de pipeline.",
        "Valider les dépendances needs entre jobs.",
    ];
    let snapshot = window().freeze(
        entries
            .iter()
            .enumerate()
            .map(|(i, message)| {
                let mut activity = card(&i.to_string(), "Alice", Status::InProgress, 0);
                activity.sections.summary = message.to_string();
                activity
            })
            .collect(),
    );
    let summary = ollama::generate(&app.client, &app.cfg, &snapshot)
        .await
        .unwrap();
    let text = &summary.members[0].sections[1];
    assert!(text.contains("3 sujets"));
    assert!(text.contains("définition et la validation des pipelines"));
    assert!(text.contains("champs du YAML") && text.contains("variables de pipeline"));
    assert!(!text.contains("Yes") && !text.contains("dépendances needs"));
}

#[tokio::test]
async fn p10_i04_keeps_profiles_without_updates_without_calling_model() {
    let (app, mock, _) = fixture().await;
    let snapshot = window().freeze(
        ["A", "B", "C"]
            .into_iter()
            .map(|p| card("ancien", p, Status::Paused, -100))
            .collect(),
    );
    let summary = ollama::generate(&app.client, &app.cfg, &snapshot)
        .await
        .unwrap();
    assert!(summary.overview.contains("Aucune fiche"));
    assert_eq!(summary.members.len(), 3);
    assert!(
        summary
            .members
            .iter()
            .all(|member| member.sections.iter().all(String::is_empty))
    );
    let empty = window().freeze(vec![]);
    let blank = ollama::generate(&app.client, &app.cfg, &empty)
        .await
        .unwrap();
    assert_eq!(empty.report(105, &blank).len(), 1);
    assert!(mock.received_requests().await.unwrap().is_empty());
}

#[tokio::test]
async fn p10_i05_per_profile_budgets_keep_all_cards_or_report_explicit_failure() {
    let (mut app, mock, _) = fixture().await;
    Arc::make_mut(&mut app.cfg).max_input = 2000;
    model(&mock).await;
    let mut list = Vec::new();
    for profile in ["Alice", "Bob", "Carol"] {
        for n in 0..6 {
            let mut item = card(&format!("{profile}{n}"), profile, Status::Blocked, 0);
            item.sections.blockers = "Point bloquant ".repeat(100);
            item.sections.summary = "Objectif ".repeat(200);
            list.push(item);
        }
    }
    let snapshot = window().freeze(list);
    let summary = ollama::generate(&app.client, &app.cfg, &snapshot)
        .await
        .unwrap();
    assert_eq!(summary.members.len(), 3);
    let requests = calls(&mock, "/api/chat").await;
    assert_eq!(requests.len(), 3);
    for req in requests {
        let body: Value = req.body_json().unwrap();
        let data = body["messages"][1]["content"]
            .as_str()
            .unwrap()
            .split_once('\n')
            .unwrap()
            .1;
        assert!(units(data) <= 2000);
        let input: Value = serde_json::from_str(data).unwrap();
        let cards = input["Activities"].as_array().unwrap();
        assert_eq!(cards.len(), 6);
        assert!(
            cards
                .iter()
                .all(|a| a["Context"].as_str().unwrap().contains("Point bloquant"))
        );
    }
    let cards = snapshot.activities.iter().collect::<Vec<_>>();
    assert!(facts::input(&snapshot.window, &cards, 50).is_err());
}

#[tokio::test]
async fn p10_i06_omitted_blocker_is_restored_from_recorded_facts() {
    let (app, mock, _) = fixture().await;
    model(&mock).await;
    let mut item = card("[TEST] outbox", "Alice", Status::Blocked, 0);
    item.sections.blockers = "La reprise après publication reste à arbitrer.".into();
    let summary = ollama::generate(&app.client, &app.cfg, &window().freeze(vec![item]))
        .await
        .unwrap();
    assert!(
        summary.members[0].sections[2].contains("la reprise après publication reste à arbitrer")
    );
    assert!(summary.overview.starts_with("Jeu de test fictif."));
}

#[tokio::test]
async fn p10_u07_reenable_and_resume_generated_summary_after_lost_discord_response() {
    let (mut app, mock, forum) = fixture().await;
    github(&mock).await;
    model(&mock).await;
    cycle(&app).await.unwrap();
    assert!(calls(&mock, "/api/chat").await.is_empty());
    Arc::make_mut(&mut app.cfg).summary_enabled = true;
    *forum.lose_receipt.lock().unwrap() = Some("Synthèse".into());
    cycle(&app).await.unwrap();
    let frozen = load_summary(&app, DATE).await.unwrap().unwrap();
    let (status, attempts, due) = state(&app, SUMMARY).await;
    assert_eq!(status, "pending");
    assert_eq!(attempts, 1);
    set_clock(&mut app, due);
    cycle(&app).await.unwrap();
    assert_eq!(state(&app, SUMMARY).await.0, "completed");
    assert_eq!(frozen, load_summary(&app, DATE).await.unwrap().unwrap());
    assert_eq!(calls(&mock, "/api/chat").await.len(), 1);
    assert_eq!(calls(&mock, TREE).await.len(), 1);
    assert_eq!(forum.posts.lock().unwrap().len(), 2);
    assert_eq!(forum.attempts.lock().unwrap().len(), 3);
}

#[test]
fn p10_u08_one_embed_per_person_in_order() {
    let members = ["Alice", "Bob", "Carol"]
        .into_iter()
        .map(|name| Member {
            profile: name.into(),
            sections: Default::default(),
        })
        .collect();
    let pages = window().freeze(vec![]).report(
        105,
        &Summary {
            overview: "Équipe".into(),
            members,
        },
    );
    assert_eq!(pages.len(), 3);
    for (post, name) in pages.iter().zip(["Alice", "Bob", "Carol"]) {
        assert_eq!(post.embeds.len(), 1);
        assert_eq!(post.embeds[0]["title"], name);
        assert_eq!(post.embeds[0]["fields"].as_array().unwrap().len(), 4);
    }
}

#[test]
fn p10_u09_safe_mentions_four_fields_and_empty_defaults() {
    let summary = Summary {
        overview: "Équipe @everyone ✅".into(),
        members: vec![Member {
            profile: "Alice".into(),
            sections: [
                "Rapport livré 🟢".into(),
                "En cours".into(),
                "Attente".into(),
                String::new(),
            ],
        }],
    };
    let pages = window().freeze(vec![]).report(105, &summary);
    let page = &pages[0];
    assert!(
        page.content
            .contains("04/11/2026 à 09:00 au 05/11/2026 à 09:00")
    );
    assert!(page.content.contains("@\u{200b}everyone"));
    assert!(!page.content.contains("✅"));
    let fields = page.embeds[0]["fields"].as_array().unwrap();
    assert_eq!(fields.len(), 4);
    assert_eq!(fields[0]["name"], "Travaux terminés");
    assert!(!fields[0]["value"].as_str().unwrap().contains("🟢"));
    assert_eq!(fields[3]["value"], "Aucun point de vigilance signalé.");
}

async fn pull_fixture(name: &str, digest: &str) -> MockServer {
    let mock = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/pull"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({"status":"success"})))
        .mount(&mock)
        .await;
    tags(&mock, name, digest).await;
    mock
}

#[tokio::test]
async fn p10_u10_provision_rejects_mismatched_digest() {
    let mock = pull_fixture(MODEL, &"0".repeat(64)).await;
    assert!(ollama::pull(&mock.uri(), MODEL, DIGEST_HEX).await.is_err());
    assert_eq!(mock.received_requests().await.unwrap().len(), 2);
}

#[tokio::test]
async fn p10_u11_invalid_expected_digest_rejected_before_pull() {
    let mock = pull_fixture(MODEL, DIGEST_HEX).await;
    assert!(
        ollama::pull(&mock.uri(), MODEL, "sha256:abc")
            .await
            .is_err()
    );
    assert!(mock.received_requests().await.unwrap().is_empty());
}

#[tokio::test]
async fn p10_u12_provision_pulls_then_verifies_sha256() {
    let mock = pull_fixture(MODEL, DIGEST_HEX).await;
    ollama::pull(&mock.uri(), MODEL, &format!("sha256:{DIGEST_HEX}"))
        .await
        .unwrap();
    let requests = mock.received_requests().await.unwrap();
    assert_eq!(requests[0].url.path(), "/api/pull");
    assert_eq!(
        requests[0].body_json::<Value>().unwrap(),
        json!({"model":MODEL, "stream":false})
    );
    assert_eq!(requests[1].url.path(), "/api/tags");
}

#[tokio::test]
async fn p10_u13_provision_rejects_missing_model() {
    let mock = pull_fixture("other:1b", DIGEST_HEX).await;
    assert!(ollama::pull(&mock.uri(), MODEL, DIGEST_HEX).await.is_err());
}

#[test]
fn rejects_empty_or_unreadable_response_and_uses_fallback_for_bad_fields() {
    let item = card("Pipeline", "Alice", Status::Completed, 1);
    for text in ["", "  ", "null", "broken", "[]"] {
        let err = ollama::parse(&json!({"message":{"content":text}}), &[&item]).unwrap_err();
        assert!(!queue::classify(&err).retryable);
    }
    let body =
        json!({"completed":"La préparation du contrat de pipeline est sur https://exemple.net"});
    let text = format!("```json\n{body}\n```");
    let sections = ollama::parse(&json!({"message":{"content":text}}), &[&item]).unwrap();
    assert!(!sections[0].contains("http"));
    assert!(sections[0].contains("contrat de pipeline documenté"));
}

#[tokio::test]
async fn rejects_bad_blob_encoding_base64_and_utf8() {
    let (app, mock, _) = fixture().await;
    Mock::given(path(TREE))
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"tree":[{"path":PATH,"type":"blob","sha":"abc123"}]})),
        )
        .mount(&mock)
        .await;
    for (encoding, content) in [("utf-8", DOCUMENT), ("base64", "@bad"), ("base64", "/w==")] {
        Mock::given(path("/repos/acme/cards/git/blobs/abc123"))
            .respond_with(
                ResponseTemplate::new(200)
                    .set_body_json(json!({"encoding":encoding, "content":content})),
            )
            .up_to_n_times(1)
            .mount(&mock)
            .await;
        assert!(
            source::load(&app.github, "acme/cards", "main")
                .await
                .is_err()
        );
    }
}

#[tokio::test]
async fn fifth_temporary_failure_stops_fact_publication_until_manual_requeue() {
    let (mut app, mock, forum) = fixture().await;
    Mock::given(path(TREE))
        .respond_with(ResponseTemplate::new(503))
        .up_to_n_times(5)
        .mount(&mock)
        .await;
    github(&mock).await;
    for attempt in 1..=5 {
        cycle(&app).await.unwrap();
        let (status, attempts, due) = state(&app, DIGEST).await;
        assert_eq!(attempts, attempt);
        assert_eq!(status, if attempt < 5 { "pending" } else { "failed" });
        set_clock(&mut app, due);
    }
    cycle(&app).await.unwrap();
    assert!(forum.posts.lock().unwrap().is_empty());
    assert_eq!(queue::requeue(&app, DIGEST).await.unwrap(), 1);
    cycle(&app).await.unwrap();
    assert_eq!(state(&app, DIGEST).await.0, "completed");
    assert_eq!(forum.posts.lock().unwrap().len(), 1);
}

#[tokio::test]
async fn repeated_wall_hour_schedules_one_digest_on_first_occurrence() {
    let (mut app, mock, forum) = fixture().await;
    github(&mock).await;
    let cfg = Arc::make_mut(&mut app.cfg);
    cfg.hour = 2;
    cfg.minute = 30;
    for (instant, expected) in [
        ("2026-10-25T00:29:00Z", 0),
        ("2026-10-25T00:30:00Z", 1),
        ("2026-10-25T01:30:00Z", 1),
    ] {
        set_clock(&mut app, time(instant).timestamp_millis());
        cycle(&app).await.unwrap();
        assert_eq!(forum.attempts.lock().unwrap().len(), expected);
    }
}
