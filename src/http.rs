use crate::{App, queue, storage};
use axum::{
    Json, Router,
    extract::{Path, Request, State},
    http::{HeaderValue, Method, StatusCode, header},
    middleware::{self, Next},
    response::{Html, IntoResponse, Redirect, Response},
    routing::{get, post},
};
use serde_json::{Value, json};
use sha2::{Digest, Sha256};
use std::{collections::HashMap, sync::Mutex};
use subtle::ConstantTimeEq;
use utoipa::OpenApi;

#[derive(Default)]
pub struct Limits(Mutex<HashMap<String, (i64, u32)>>);
impl Limits {
    fn retry_after(&self, login: &str, max: u32, now: i64) -> Option<i64> {
        let mut windows = self.0.lock().unwrap_or_else(|e| e.into_inner());
        let (start, count) = windows.entry(login.to_owned()).or_insert((now, 0));
        const HOUR: i64 = 3_600_000;
        let elapsed = now - *start;
        if elapsed >= HOUR {
            *start += elapsed / HOUR * HOUR;
            *count = 0;
        }
        if *count >= max {
            return Some((*start + HOUR - now + 999) / 1000);
        }
        *count += 1;
        None
    }
}

pub fn problem(status: u16, code: &str, title: &str, errors: Option<Value>) -> Response {
    let mut body = json!({
        "type":"about:blank", "status":status, "errorCode":code, "title":title,
        "traceId":uuid::Uuid::new_v4()
    });
    if let Some(errors) = errors {
        body["errors"] = errors;
    }
    let mut response = (StatusCode::from_u16(status).unwrap(), Json(body)).into_response();
    let headers = response.headers_mut();
    let business_error = matches!(
        code,
        "question_not_found" | "idempotency_conflict" | "unexpected_error"
    ) || (code == "invalid_question" && title == "Invalid question");
    if business_error {
        headers.insert(
            header::CACHE_CONTROL,
            HeaderValue::from_static("no-cache,no-store"),
        );
        headers.insert(header::EXPIRES, HeaderValue::from_static("-1"));
        headers.insert(header::PRAGMA, HeaderValue::from_static("no-cache"));
        headers.insert(
            header::CONTENT_TYPE,
            HeaderValue::from_static("application/problem+json"),
        );
    } else {
        headers.insert(
            header::CONTENT_TYPE,
            HeaderValue::from_static("application/problem+json; charset=utf-8"),
        );
    }
    response
}

async fn authorize(
    State((app, service_only)): State<(App, bool)>,
    mut request: Request,
    next: Next,
) -> Response {
    let token = request
        .headers()
        .get(header::AUTHORIZATION)
        .and_then(|h| h.to_str().ok())
        .and_then(|s| s.split_once(' '))
        .filter(|(scheme, _)| scheme.eq_ignore_ascii_case("bearer"))
        .map_or("", |(_, value)| value.trim());
    let hash = Sha256::digest(token);
    let matches = |secret: &str| bool::from(hash.ct_eq(&Sha256::digest(secret)));
    let service = matches(&app.cfg.service_token);
    let client = app.cfg.clients.iter().find(|(_, secret)| matches(secret));
    if !service && client.is_none() {
        let mut resp = problem(401, "unauthenticated", "Authentication required", None);
        resp.headers_mut()
            .insert(header::WWW_AUTHENTICATE, HeaderValue::from_static("Bearer"));
        return resp;
    }
    if service != service_only {
        return problem(403, "forbidden", "Access forbidden", None);
    }
    if let Some((login, _)) = client {
        if request.method() == Method::POST
            && let Some(delay) = app
                .limits
                .retry_after(login, app.cfg.max_questions, app.now())
        {
            let mut resp = problem(429, "rate_limited", "Question rate limit reached", None);
            resp.headers_mut().insert(header::RETRY_AFTER, delay.into());
            return resp;
        }
        request.extensions_mut().insert(login.clone());
    }
    next.run(request).await
}

async fn live() -> Json<Value> {
    Json(json!({"status":"live"}))
}
async fn ready(State(app): State<App>) -> Response {
    if storage::ready(&app.db).await {
        Json(json!({"status":"ready"})).into_response()
    } else {
        StatusCode::SERVICE_UNAVAILABLE.into_response()
    }
}
async fn status(State(app): State<App>) -> Response {
    match queue::statuses(&app).await {
        Ok(queues) => Json(json!({
            "status":"available",
            "teamMembersConfigured":app.cfg.team.len(),
            "queues":queues
        }))
        .into_response(),
        Err(_) => problem(500, "unexpected_error", "Unexpected server error", None),
    }
}
async fn requeue(State(app): State<App>, Path(name): Path<String>) -> Response {
    if !queue::NAMES.contains(&name.as_str()) {
        return problem(404, "queue_not_found", "Unknown durable queue", None);
    }
    match queue::requeue(&app, &name).await {
        Ok(count) => Json(json!({"queue":name,"requeued":count})).into_response(),
        Err(_) => problem(500, "unexpected_error", "Unexpected server error", None),
    }
}

pub fn router(app: App) -> Router {
    let development = [
        "ASPNETCORE_ENVIRONMENT",
        "DOTNET_ENVIRONMENT",
        "RUSTKINS_ENVIRONMENT",
    ]
    .iter()
    .any(|key| std::env::var(key).is_ok_and(|v| v.eq_ignore_ascii_case("Development")));
    routes(app, development)
}
fn routes(app: App, development: bool) -> Router {
    let service = Router::new()
        .route("/internal/status", get(status))
        .route("/internal/status/queues/{queue}/requeue", post(requeue))
        .route_layer(middleware::from_fn_with_state(
            (app.clone(), true),
            authorize,
        ));
    let questions = crate::questions::router().route_layer(middleware::from_fn_with_state(
        (app.clone(), false),
        authorize,
    ));
    let mut router = Router::new()
        .route("/health/live", get(live))
        .route("/health/ready", get(ready))
        .merge(service)
        .merge(questions)
        .merge(crate::github::router());
    if development {
        router = router
            .route("/openapi/v1.json", get(|| async { Json(spec()) }))
            .route(
                "/scalar",
                get(|| async { Redirect::temporary("/scalar/v1") }),
            )
            .route(
                "/scalar/v1",
                get(|| async { Html(include_str!("../docs/scalar.html")) }),
            );
    }
    router
        .layer(middleware::map_response(
            |mut response: Response| async move {
                if response
                    .headers()
                    .get(header::CONTENT_TYPE)
                    .is_some_and(|v| v == "application/json")
                {
                    response.headers_mut().insert(
                        header::CONTENT_TYPE,
                        HeaderValue::from_static("application/json; charset=utf-8"),
                    );
                }
                response
            },
        ))
        .with_state(app)
}

#[derive(OpenApi)]
#[openapi(components(schemas(queue::Status)))]
struct ApiDoc;

fn spec() -> Value {
    let mut api = serde_json::to_value(ApiDoc::openapi()).unwrap();
    let extra: Value =
        serde_json::from_str(include_str!("../docs/contract.json")).expect("checked API contract");
    api["paths"] = extra["paths"].clone();
    api["components"]["securitySchemes"] = extra["securitySchemes"].clone();
    api["components"]["schemas"]
        .as_object_mut()
        .unwrap()
        .extend(extra["schemas"].as_object().unwrap().clone());
    api
}

#[cfg(test)]
mod tests;
