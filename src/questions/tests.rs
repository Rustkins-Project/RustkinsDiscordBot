use super::*;
use crate::{discord::fixtures::*, http::router, storage, test_app};
use axum::{
    body::{Body, to_bytes},
    http::{HeaderMap, Request},
};
use serde_json::json;
use std::sync::Arc;
use tower::ServiceExt;
use wiremock::{MockServer, ResponseTemplate, matchers::body_partial_json};

const NOW: i64 = 1_767_312_000_000;
const DECISION: &str = "  Décision de l’équipe, \"A\"\n🦀 ";
const PATH: &str = "/internal/questions";

fn input() -> Value {
    json!({"idempotency_key":Uuid::new_v4(),"title":"Titre","question":"Quelle option ?",
        "context":"Équipe","references":[{"label":"PR","url":"https://github.com/acme/repo/pull/42"}]})
}

fn selected() -> Selection<'static> {
    Selection {
        guild: 1,
        thread: 40,
        message: 777,
        content: DECISION,
        author: 22,
        validator: 11,
    }
}

async fn request(
    app: &App,
    path: &str,
    token: &str,
    payload: Option<Value>,
) -> (u16, HeaderMap, Value) {
    let req = Request::builder()
        .uri(path)
        .method(if payload.is_some() { "POST" } else { "GET" })
        .header("Content-Type", "application/json; charset=utf-8")
        .header("Authorization", format!("Bearer {token}"))
        .body(Body::from(
            payload.map(|p| p.to_string()).unwrap_or_default(),
        ))
        .unwrap();
    let (parts, body) = router(app.clone()).oneshot(req).await.unwrap().into_parts();
    let json = serde_json::from_slice(&to_bytes(body, 1_000_000).await.unwrap()).unwrap();
    (parts.status.as_u16(), parts.headers, json)
}

async fn submit(app: &App, data: Value, expected: u16) -> Value {
    let (status, _, json) = request(app, PATH, &"a".repeat(32), Some(data)).await;
    assert_eq!(status, expected, "{json}");
    json
}

async fn question(app: &App, id: &str) -> Question {
    let mut db = app.db.acquire().await.unwrap();
    load(&mut db, id, None).await.unwrap().unwrap()
}

async fn seed(app: &App, data: Value) -> Question {
    create(app, "alice", &serde_json::from_value(data).unwrap())
        .await
        .unwrap()
        .unwrap()
}

async fn setup() -> (App, MockServer) {
    let mut app = test_app().await;
    app.clock = Arc::new(|| NOW);
    let server;
    (app.discord, server) = discord().await;
    (app, server)
}

async fn expect_post(server: &MockServer) {
    empty_forum(server).await;
    route("POST", "channels/102/threads")
        .and(body_partial_json(json!({
            "message":{"allowed_mentions":{"parse":[],"users":[],"roles":[]}}
        })))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(json!({"id":"40","message":{"id":"41"}})),
        )
        .expect(1)
        .mount(server)
        .await;
}

async fn published() -> (App, MockServer, String) {
    let (app, server) = setup().await;
    expect_post(&server).await;
    let id = seed(&app, input()).await.id;
    cycle(&app).await.unwrap();
    assert_eq!(question(&app, &id).await.publication, "published");
    (app, server, id)
}

async fn expect_notice(server: &MockServer, thread: u64) {
    let path = format!("channels/{thread}/messages");
    respond(server, "GET", &path, json!([])).await;
    respond(server, "POST", &path, json!({})).await;
}

#[tokio::test]
async fn p04_i01_client_contract_owner_and_idempotency() {
    let (app, server) = setup().await;
    let data = input();
    assert_eq!(
        request(&app, PATH, "incorrect", Some(data.clone())).await.0,
        401
    );
    assert_eq!(
        request(&app, PATH, &app.cfg.service_token, Some(data.clone()))
            .await
            .0,
        403
    );
    let first = submit(&app, data.clone(), 202).await;
    let id = first["question_id"].as_str().unwrap();
    assert_ne!(first["question_id"], data["idempotency_key"]);
    assert_eq!(
        first,
        json!({"question_id":id,"publication_status":"pending","status":"pending",
        "discord_thread_url":null,"answer":null})
    );
    let mut reordered = data.clone();
    reordered["ignored"] = json!("Extra field");
    assert_eq!(submit(&app, reordered, 202).await, first);
    let mut changed = data.clone();
    changed["title"] = json!(" Titre ");
    assert_eq!(
        submit(&app, changed, 409).await["errorCode"],
        "idempotency_conflict"
    );
    expect_post(&server).await;
    cycle(&app).await.unwrap();
    assert!(
        !answer(
            &app,
            Selection {
                content: "  ",
                ..selected()
            }
        )
        .await
        .unwrap()
    );
    assert!(
        !answer(
            &app,
            Selection {
                thread: 52,
                ..selected()
            }
        )
        .await
        .unwrap()
    );
    assert!(answer(&app, selected()).await.unwrap());
    assert!(
        !answer(
            &app,
            Selection {
                content: "modifié",
                ..selected()
            }
        )
        .await
        .unwrap()
    );
    let path = format!("{PATH}/{id}");
    let (status, _, result) = request(&app, &path, &"a".repeat(32), None).await;
    assert_eq!(status, 200);
    assert_eq!(result["status"], "answered");
    assert_eq!(result["publication_status"], "published");
    assert_eq!(
        result["discord_thread_url"],
        "https://discord.com/channels/1/40"
    );
    assert_eq!(result["answer"]["content"], DECISION);
    assert_eq!(
        result["answer"]["discord_message_url"],
        "https://discord.com/channels/1/40/777"
    );
    assert_eq!(result["answer"]["answered_by_discord_id"], "22");
    assert_eq!(result["answer"]["validated_by_discord_id"], "11");
    assert!(
        result["answer"]["validated_at"]
            .as_str()
            .unwrap()
            .ends_with("+00:00")
    );
    assert_eq!(request(&app, &path, &"b".repeat(32), None).await.0, 404);
    let (status, _, other) = request(&app, PATH, &"b".repeat(32), Some(data)).await;
    assert_eq!(status, 202);
    assert_ne!(other["question_id"], id);
}

#[tokio::test]
async fn p04_i02_retries_use_the_rate_limit() {
    let mut app = test_app().await;
    app.clock = Arc::new(|| NOW);
    Arc::make_mut(&mut app.cfg).max_questions = 1;
    let data = input();
    let first = submit(&app, data.clone(), 202).await;
    let (status, headers, body) = request(&app, PATH, &"a".repeat(32), Some(data.clone())).await;
    assert_eq!(status, 429);
    assert_eq!(headers["Retry-After"], "3600");
    assert_eq!(body["errorCode"], "rate_limited");
    assert_eq!(
        request(&app, PATH, &"b".repeat(32), Some(input())).await.0,
        202
    );
    app.clock = Arc::new(|| NOW + 3_600_000);
    assert_eq!(submit(&app, data, 202).await, first);
}

#[tokio::test]
async fn p04_i03_restart_and_races_on_disk() {
    let (mut app, server) = setup().await;
    let file = tempfile::NamedTempFile::new().unwrap();
    let path = file.path().to_str().unwrap();
    app.db = storage::open(path, true).await.unwrap();
    storage::migrate(&app.db).await.unwrap();
    let data = input();
    let (a, b) = tokio::join!(submit(&app, data.clone(), 202), submit(&app, data, 202));
    assert_eq!(a, b);
    let id = a["question_id"].as_str().unwrap();
    app.db.close().await;
    app.db = storage::open(path, false).await.unwrap();
    expect_post(&server).await;
    cycle(&app).await.unwrap();
    let (x, y) = tokio::join!(
        answer(&app, selected()),
        answer(
            &app,
            Selection {
                validator: 33,
                ..selected()
            }
        )
    );
    assert_ne!(x.unwrap(), y.unwrap());
    app.db.close().await;
    app.db = storage::open(path, false).await.unwrap();
    respond(
        &server,
        "GET",
        "channels/40",
        thread(40, 102, "titre", false),
    )
    .await;
    respond(&server, "PATCH", "channels/40/messages/41", json!({})).await;
    expect_notice(&server, 40).await;
    cycle(&app).await.unwrap();
    cycle(&app).await.unwrap();
    assert_eq!(question(&app, id).await.answer.unwrap(), DECISION);
    assert_eq!(
        sqlx::query_scalar::<_, i64>("SELECT count(*) FROM queue WHERE state='completed'")
            .fetch_one(&app.db)
            .await
            .unwrap(),
        2
    );
    assert_eq!(
        sqlx::query_scalar::<_, i64>("SELECT count(*) FROM audit WHERE outcome='accepted'")
            .fetch_one(&app.db)
            .await
            .unwrap(),
        1
    );
}

#[tokio::test]
async fn p04_i04_injected_clock() {
    let (mut app, _server, id) = published().await;
    app.clock = Arc::new(|| NOW + 500);
    assert!(answer(&app, selected()).await.unwrap());
    let q = question(&app, &id).await;
    assert_eq!(q.created, NOW);
    assert_eq!(q.validated, Some(NOW + 500));
}

#[tokio::test]
async fn p04_u05_known_message_validates_once() {
    let (app, _server, id) = published().await;
    let selected = Selection {
        message: u64::MAX,
        author: u64::MAX,
        ..selected()
    };
    assert!(answer(&app, selected).await.unwrap());
    let q = question(&app, &id).await;
    assert_eq!(q.author.unwrap(), u64::MAX.to_string());
    assert!(q.answer_url.unwrap().ends_with(&u64::MAX.to_string()));
    assert_eq!(queue::due(&app, NOTICES).await.unwrap().len(), 1);
}

#[tokio::test]
async fn p04_u06_unauthorized_validation_is_audited() {
    let (app, _server, id) = published().await;
    assert!(
        !answer(
            &app,
            Selection {
                validator: 999,
                ..selected()
            }
        )
        .await
        .unwrap()
    );
    assert_eq!(question(&app, &id).await.status(), "pending");
    let row: (String, String, String, String) =
        sqlx::query_as("SELECT actor,action,outcome,reference FROM audit")
            .fetch_one(&app.db)
            .await
            .unwrap();
    assert_eq!(
        row,
        (
            "999".into(),
            "question.answer.validate".into(),
            "rejected".into(),
            "thread:40".into()
        )
    );
}

enum Repair {
    ForumMoved,
    StarterDeleted,
    ThreadDeletedDuringNotice,
}

async fn repair(cause: Repair) {
    let (mut app, _original, id) = published().await;
    assert!(answer(&app, selected()).await.unwrap());
    let server;
    (app.discord, server) = discord().await;
    let changed = matches!(cause, Repair::ForumMoved);
    let forum = if changed { 222 } else { 102 };
    Arc::make_mut(&mut app.cfg).questions_forum = forum;
    if !changed {
        respond(
            &server,
            "GET",
            "channels/40",
            thread(40, 102, "titre", false),
        )
        .await;
        if matches!(cause, Repair::ThreadDeletedDuringNotice) {
            respond(&server, "PATCH", "channels/40/messages/41", json!({})).await;
            respond(&server, "GET", "channels/40/messages", json!([])).await;
            failure(&server, "POST", "channels/40/messages", 404, 10003).await;
        } else {
            failure(&server, "PATCH", "channels/40/messages/41", 404, 10008).await;
        }
    }
    identity(&server).await;
    respond(
        &server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[]}),
    )
    .await;
    respond(
        &server,
        "GET",
        &format!("channels/{forum}/threads/archived/public"),
        json!({"threads":[]}),
    )
    .await;
    respond(
        &server,
        "POST",
        &format!("channels/{forum}/threads"),
        json!({"id":"51","message":{"id":"52"}}),
    )
    .await;
    expect_notice(&server, 51).await;
    cycle(&app).await.unwrap();
    let repaired = question(&app, &id).await;
    assert_eq!(repaired.thread.unwrap(), "51");
    assert_eq!(
        repaired.answer_url.unwrap(),
        "https://discord.com/channels/1/40/777"
    );
    let requests = server.received_requests().await.unwrap();
    let reply: Value = requests.last().unwrap().body_json().unwrap();
    assert!(
        reply["content"]
            .as_str()
            .unwrap()
            .starts_with("Réponse validée par <@11>. [rustkins-question-answer:")
    );
    assert_eq!(reply["allowed_mentions"]["users"], json!([]));
}

#[tokio::test]
async fn p04_u10_repair_after_forum_change() {
    repair(Repair::ForumMoved).await;
}
#[tokio::test]
async fn p04_u11_repair_deleted_answer_post() {
    repair(Repair::StarterDeleted).await;
}

#[tokio::test]
async fn repair_thread_deleted_during_answer_notice() {
    repair(Repair::ThreadDeletedDuringNotice).await;
}

async fn existing_post(server: &MockServer, q: &Question) {
    identity(server).await;
    let marker = format!("[rustkins-question:{}]", q.id.replace('-', ""));
    respond(
        server,
        "GET",
        "guilds/1/threads/active",
        json!({"threads":[thread(40,102,&marker,false)]}),
    )
    .await;
    respond(
        server,
        "GET",
        "channels/40/messages/40",
        message(41, 99, &marker),
    )
    .await;
}

#[tokio::test]
async fn p04_u12_recover_lost_create_ack() {
    let (app, server) = setup().await;
    let q = seed(&app, input()).await;
    existing_post(&server, &q).await;
    let location = messages::send(&app, &q).await.unwrap();
    assert_eq!((location.thread, location.message), (40, 41));
    assert_eq!(server.received_requests().await.unwrap().len(), 3);
}

#[tokio::test]
async fn p04_u13_forbidden_does_not_republish_answer() {
    let (app, server, id) = published().await;
    assert!(answer(&app, selected()).await.unwrap());
    failure(&server, "GET", "channels/40", 403, 50013).await;
    let err = messages::send(&app, &question(&app, &id).await)
        .await
        .unwrap_err();
    assert_eq!(queue::classify(&err).code, "discord_http_403");
    assert_eq!(server.received_requests().await.unwrap().len(), 5);
}

#[tokio::test]
async fn p04_u15_short_post_in_question_forum() {
    let (app, server, id) = published().await;
    let requests = server.received_requests().await.unwrap();
    let body: Value = requests.last().unwrap().body_json().unwrap();
    let marker = format!("[rustkins-question:{}]", id.replace('-', ""));
    assert_eq!(body["name"], format!("Titre {marker}"));
    assert!(
        body["message"]["content"]
            .as_str()
            .unwrap()
            .ends_with(&marker)
    );
    let q = question(&app, &id).await;
    assert_eq!(
        q.location().unwrap().unwrap(),
        Location {
            forum: 102,
            thread: 40,
            message: 41
        }
    );
}

#[tokio::test]
async fn p04_u16_rate_limit_and_cancellation() {
    let (app, server) = setup().await;
    let q = seed(&app, input()).await;
    empty_forum(&server).await;
    failure(&server, "POST", "channels/102/threads", 429, 0).await;
    let err = messages::send(&app, &q).await.unwrap_err();
    assert_eq!(queue::classify(&err).code, "discord_http_429");
    server.verify().await;
    server.reset().await;
    let pending = route("GET", "guilds/1/threads/active")
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({"threads":[]}))
                .set_delay(std::time::Duration::from_secs(3)),
        )
        .expect(1)
        .mount_as_scoped(&server)
        .await;
    tokio::select! {
        () = pending.wait_until_satisfied() => (),
        _ = messages::send(&app,&q) => panic!("send finished before cancellation"),
    };
    assert_eq!(server.received_requests().await.unwrap().len(), 1);
    assert_eq!(queue::due(&app, PUBLICATIONS).await.unwrap().len(), 1);
}

#[tokio::test]
async fn p04_u17_existing_parts_are_not_sent_twice() {
    let (app, server) = setup().await;
    let mut data = input();
    data["question"] = json!("a".repeat(4000));
    data["context"] = json!("b".repeat(2000));
    let q = seed(&app, data).await;
    existing_post(&server, &q).await;
    let parts: Vec<_> = (0..4)
        .map(|i| {
            message(
                100 + i,
                99,
                &format!("[rustkins-question-part:{}:{i}]", q.id.replace('-', "")),
            )
        })
        .collect();
    route("GET", "channels/40/messages")
        .respond_with(ResponseTemplate::new(200).set_body_json(parts))
        .expect(4)
        .mount(&server)
        .await;
    messages::send(&app, &q).await.unwrap();
    assert_eq!(server.received_requests().await.unwrap().len(), 7);
}

#[tokio::test]
async fn p04_u19_worker_both_queues() {
    let (app, server, id) = published().await;
    assert!(answer(&app, selected()).await.unwrap());
    respond(
        &server,
        "GET",
        "channels/40",
        thread(40, 102, "titre", false),
    )
    .await;
    respond(&server, "PATCH", "channels/40/messages/41", json!({})).await;
    expect_notice(&server, 40).await;
    cycle(&app).await.unwrap();
    assert!(queue::due(&app, NOTICES).await.unwrap().is_empty());
    assert_eq!(question(&app, &id).await.status(), "answered");
    assert_eq!(
        sqlx::query_scalar::<_, i64>("SELECT count(*) FROM checkpoints")
            .fetch_one(&app.db)
            .await
            .unwrap(),
        2
    );
}

#[tokio::test]
async fn p04_u20_worker_keeps_processing_after_failures() {
    let (app, server, _) = published().await;
    assert!(answer(&app, selected()).await.unwrap());
    let first = seed(&app, input()).await;
    let second = seed(&app, input()).await;
    server.verify().await;
    server.reset().await;
    route("GET", "guilds/1/threads/active")
        .respond_with(
            ResponseTemplate::new(403).set_body_json(json!({"code":50013,"message":"forbidden"})),
        )
        .expect(2)
        .mount(&server)
        .await;
    failure(&server, "GET", "channels/40", 429, 0).await;
    cycle(&app).await.unwrap();
    for q in [&first, &second] {
        assert_eq!(question(&app, &q.id).await.publication, "failed");
    }
    let retry: (String, i64, String) =
        sqlx::query_as("SELECT state,attempts,last_error FROM queue WHERE name=?")
            .bind(NOTICES)
            .fetch_one(&app.db)
            .await
            .unwrap();
    assert_eq!(retry, ("pending".into(), 1, "discord_http_429".into()));
}

#[tokio::test]
async fn payload_limit_nulls_and_units() {
    let app = test_app().await;
    for (field, invalid) in [
        ("idempotency_key", json!(Uuid::nil())),
        ("title", json!("🦀".repeat(76))),
        ("question", json!("")),
        ("context", json!("a".repeat(2001))),
        ("references", json!(null)),
        ("references", json!([null])),
        (
            "references",
            json!([{"label":"link","url":"http://example.org"}]),
        ),
    ] {
        let mut data = input();
        data[field] = invalid;
        let error = submit(&app, data, 422).await;
        assert_eq!(error["errorCode"], "invalid_question");
        assert!(error["errors"].is_object());
    }
    let mut data = input();
    data["title"] = json!("🦀".repeat(75));
    submit(&app, data.clone(), 202).await;
    data["context"] = json!("x".repeat(16384));
    submit(&app, data, 413).await;
}

/// Optional interoperability check. This exercises the unmodified client in a
/// temporary home directory, with all Discord calls routed to wiremock.
#[tokio::test]
#[ignore = "requires Python 3 and the RustkinsSkills checkout"]
async fn rustkins_skills_client() -> Result<()> {
    use axum::{middleware, response::Response};
    use std::{
        path::PathBuf,
        sync::atomic::{AtomicBool, Ordering},
    };
    use tokio::{net::TcpListener, process::Command};

    let checkout = std::env::var_os("RUSTKINS_SKILLS_CHECKOUT")
        .map_or_else(|| PathBuf::from("../RustkinsSkills"), PathBuf::from);
    let script = checkout
        .join("skills/rustkins-ask-team/scripts/questions.py")
        .canonicalize()?;
    let home = tempfile::tempdir()?;
    let profile = home.path().join(".rustkins-skills");
    std::fs::create_dir(&profile)?;
    let (mut app, server) = setup().await;
    let database = home.path().join("store.db");
    let db_path = database.to_str().unwrap();
    app.db = storage::open(db_path, true).await?;
    storage::migrate(&app.db).await?;
    let start = async |app: &App| -> Result<_> {
        let listener = TcpListener::bind("127.0.0.1:0").await?;
        let url = format!("http://{}", listener.local_addr()?);
        std::fs::write(
            profile.join("config.json"),
            json!({
                "profile":"Timothy", "discord":{"base_url":url}
            })
            .to_string(),
        )?;
        let lose_ack = Arc::new(AtomicBool::new(true));
        let routes =
            router(app.clone()).layer(middleware::map_response(move |response: Response| {
                let lose_ack = lose_ack.clone();
                async move {
                    if response.status().as_u16() == 202 && lose_ack.swap(false, Ordering::SeqCst) {
                        // Model an intermediary losing the response after SQLite committed.
                        Response::builder().status(502).body(Body::empty()).unwrap()
                    } else {
                        response
                    }
                }
            }));
        Ok(tokio::spawn(
            async move { axum::serve(listener, routes).await },
        ))
    };
    let run = async |args: &[&str], success: bool| -> Result<Value> {
        let output = Command::new("python3")
            .arg("-I")
            .arg(&script)
            .args(args)
            .current_dir(home.path())
            .env_clear()
            .env("HOME", home.path())
            .env("USERPROFILE", home.path())
            .env("RUSTKINS_DISCORD_AI_TOKEN", "a".repeat(32))
            .output()
            .await?;
        assert_eq!(
            output.status.success(),
            success,
            "{}",
            String::from_utf8_lossy(&output.stderr)
        );
        if success {
            Ok(serde_json::from_slice(&output.stdout)?)
        } else {
            assert!(String::from_utf8_lossy(&output.stderr).contains("502"));
            Ok(Value::Null)
        }
    };
    let mut payload = input();
    payload.as_object_mut().unwrap().remove("idempotency_key");
    payload["question"] = json!("L’équipe a dit \"go\" ?\n🦀");
    std::fs::write(home.path().join("question.json"), payload.to_string())?;
    let task = start(&app).await?;
    let prepared = run(&["prepare", "--input", "question.json"], true).await?;
    run(&["submit", "--input", "question.json"], false).await?;
    let retry = run(&["submit", "--input", "question.json"], true).await?;
    let id = retry["question_id"].as_str().unwrap();
    assert_ne!(prepared["idempotency_key"], id);
    assert_eq!(run(&["list"], true).await?[0]["question_id"], id);
    assert_eq!(
        sqlx::query_scalar::<_, i64>("SELECT count(*) FROM questions")
            .fetch_one(&app.db)
            .await?,
        1
    );
    expect_post(&server).await;
    cycle(&app).await?;
    let get = ["get", "--question-id", id];
    assert_eq!(run(&get, true).await?["publication_status"], "published");
    assert!(answer(&app, selected()).await?);
    task.abort();
    let _ = task.await;
    app.db.close().await;
    app.db = storage::open(db_path, false).await?;
    let task = start(&app).await?;
    let answered = run(&get, true).await?;
    assert_eq!(answered["status"], "answered");
    assert_eq!(answered["answer"]["content"], DECISION);
    assert_eq!(answered["answer"]["validated_by_discord_id"], "11");
    task.abort();
    let _ = task.await;
    app.db.close().await;
    Ok(())
}

#[tokio::test]
async fn long_post_preserves_preview_budget_and_only_sends_missing_parts() {
    let (app, server) = setup().await;
    let mut data = input();
    data["question"] = json!("c".repeat(3990));
    data["context"] = json!("C".repeat(1990));
    let q = seed(&app, data).await;
    let compact = q.id.replace('-', "");
    let suffix = format!("[rustkins-question:{compact}]");
    expect_post(&server).await;
    let first = format!("[rustkins-question-part:{compact}:0]");
    route("GET", "channels/40/messages")
        .respond_with(ResponseTemplate::new(200).set_body_json([message(111, 99, &first)]))
        .expect(4)
        .mount(&server)
        .await;
    route("POST", "channels/40/messages")
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({})))
        .expect(3)
        .mount(&server)
        .await;
    messages::send(&app, &q).await.unwrap();
    let requests = server.received_requests().await.unwrap();
    let body: Value = requests[3].body_json().unwrap();
    let preview = body["message"]["content"].as_str().unwrap();
    assert_eq!(crate::discord::text::units(preview), 1900);
    assert!(preview.ends_with(&suffix));
    for (index, request) in requests
        .iter()
        .filter(|r| r.method.as_str() == "POST")
        .skip(1)
        .enumerate()
    {
        let body: Value = request.body_json().unwrap();
        let content = body["content"].as_str().unwrap();
        assert!(content.ends_with(&format!("[rustkins-question-part:{compact}:{}]", index + 1)));
        assert!(crate::discord::text::units(content) <= 2000);
    }
}
