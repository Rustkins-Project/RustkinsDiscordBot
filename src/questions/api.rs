use super::{Ask, Question, create, load};
use crate::{App, discord::text::units, http::problem};
use axum::{
    Extension, Json, Router,
    extract::{DefaultBodyLimit, Path, State, rejection::JsonRejection},
    http::StatusCode,
    response::{IntoResponse, Response},
    routing::{get, post},
};
use chrono::{DateTime, Utc};
use serde_json::{Value, json};
use url::Url;
use uuid::Uuid;

pub fn router() -> Router<App> {
    Router::new()
        .route(
            "/internal/questions",
            post(ask).layer(DefaultBodyLimit::max(16_384)),
        )
        .route("/internal/questions/{questionId}", get(read))
}

fn validation(input: &Ask) -> Value {
    let mut errors = json!({});
    if input.idempotency_key.is_nil() {
        errors["idempotency_key"] = json!(["A non-empty idempotency key is required."]);
    }
    let check = |field: &str, value: &str, max: usize, errors: &mut Value| {
        if value.trim().is_empty() || units(value) > max {
            errors[field] = json!([format!(
                "A non-empty value of at most {max} characters is required."
            )]);
        }
    };
    check("title", &input.title, 150, &mut errors);
    check("question", &input.question, 4000, &mut errors);
    check("context", &input.context, 2000, &mut errors);
    if input.references.len() > 10 {
        errors["references"] = json!(["At most 10 references are allowed."]);
    } else {
        for (index, link) in input.references.iter().enumerate() {
            check(
                &format!("references[{index}].label"),
                &link.label,
                100,
                &mut errors,
            );
            if units(&link.url) > 500
                || !Url::parse(&link.url).is_ok_and(|url| url.scheme() == "https" && url.has_host())
            {
                errors[format!("references[{index}].url")] =
                    json!(["An absolute HTTPS URL of at most 500 characters is required."]);
            }
        }
    }
    errors
}

fn json_response(question: Question) -> Json<Value> {
    let thread_url = question
        .guild
        .as_ref()
        .zip(question.thread.as_ref())
        .map(|(guild, thread)| format!("https://discord.com/channels/{guild}/{thread}"));
    let answer = question.validated.map(|ms| json!({
        "content": question.answer,
        "discord_message_url": question.answer_url,
        "answered_by_discord_id": question.author,
        "validated_by_discord_id": question.validator,
        "validated_at": DateTime::<Utc>::from_timestamp_millis(ms).map(|time| time.to_rfc3339()),
    }));
    Json(json!({
        "question_id": question.id,
        "status": question.status(),
        "publication_status": question.publication,
        "discord_thread_url": thread_url,
        "answer": answer,
    }))
}

async fn ask(
    State(app): State<App>,
    Extension(owner): Extension<String>,
    body: Result<Json<Value>, JsonRejection>,
) -> Response {
    let payload = match body {
        Ok(Json(value)) => value,
        Err(error) if error.status() == StatusCode::PAYLOAD_TOO_LARGE => {
            return problem(413, "payload_too_large", "Request body too large", None);
        }
        Err(error) if error.status() == StatusCode::UNSUPPORTED_MEDIA_TYPE => {
            return problem(415, "unsupported_media_type", "Expected JSON", None);
        }
        Err(_) => {
            return problem(
                422,
                "invalid_question",
                "Invalid request payload",
                Some(
                    json!({"$": ["The value is invalid."],"request":["The request field is required."]}),
                ),
            );
        }
    };
    let invalid_payload = |errors| {
        problem(
            422,
            "invalid_question",
            "Invalid request payload",
            Some(errors),
        )
    };
    let mut missing = json!({});
    for (field, label) in [
        ("title", "Title"),
        ("question", "Question"),
        ("context", "Context"),
        ("references", "References"),
    ] {
        if payload[field].is_null() {
            missing[field] = json!([format!("The {label} field is required.")]);
        }
    }
    if missing != json!({}) {
        return invalid_payload(missing);
    }
    if payload["references"]
        .as_array()
        .is_some_and(|refs| refs.iter().any(Value::is_null))
    {
        return problem(
            422,
            "invalid_question",
            "Invalid question",
            Some(json!({"references":["References must not contain null values."]})),
        );
    }
    let Ok(input) = serde_json::from_value::<Ask>(payload) else {
        return invalid_payload(
            json!({"$":["The value is invalid."],"request":["The request field is required."]}),
        );
    };
    let errors = validation(&input);
    if errors != json!({}) {
        return problem(422, "invalid_question", "Invalid question", Some(errors));
    }
    match create(&app, &owner, &input).await {
        Ok(Some(question)) => (StatusCode::ACCEPTED, json_response(question)).into_response(),
        Ok(None) => problem(
            409,
            "idempotency_conflict",
            "Idempotency key conflict",
            None,
        ),
        Err(_) => storage_error(),
    }
}

async fn read(
    State(app): State<App>,
    Extension(owner): Extension<String>,
    Path(id): Path<String>,
) -> Response {
    let missing = || problem(404, "question_not_found", "Question not found", None);
    let Ok(id) = Uuid::parse_str(&id) else {
        return StatusCode::NOT_FOUND.into_response();
    };
    let Ok(mut db) = app.db.acquire().await else {
        return storage_error();
    };
    match load(&mut db, &id.to_string(), Some(&owner)).await {
        Ok(Some(question)) => json_response(question).into_response(),
        Ok(None) => missing(),
        Err(_) => storage_error(),
    }
}

fn storage_error() -> Response {
    tracing::error!("Question API storage operation failed");
    problem(500, "unexpected_error", "Unexpected server error", None)
}
