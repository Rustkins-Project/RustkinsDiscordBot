use super::*;
use crate::test_app;
use axum::{
    body::{Body, to_bytes},
    http::HeaderMap,
};
use tower::ServiceExt;
async fn request(router: Router, path: &str, token: &str) -> (u16, HeaderMap, Value) {
    let method = if path.ends_with("requeue") {
        Method::POST
    } else {
        Method::GET
    };
    let request = Request::builder()
        .method(method)
        .uri(path)
        .header("Authorization", format!("Bearer {token}"))
        .body(Body::empty())
        .unwrap();
    let response = router.oneshot(request).await.unwrap();
    let (parts, body) = response.into_parts();
    let bytes = to_bytes(body, 1_000_000).await.unwrap();
    (
        parts.status.as_u16(),
        parts.headers,
        serde_json::from_slice(&bytes).unwrap_or_default(),
    )
}
#[tokio::test]
async fn p01_i01_readiness_and_legacy_guard() {
    let mut app = test_app().await;
    app.db = storage::open(":memory:", true).await.unwrap();
    let router = routes(app.clone(), false);
    assert_eq!(
        request(router.clone(), "/health/live", "").await.2["status"],
        "live"
    );
    assert_eq!(request(router.clone(), "/health/ready", "").await.0, 503);
    sqlx::query("CREATE TABLE __EFMigrationsHistory(version TEXT)")
        .execute(&app.db)
        .await
        .unwrap();
    assert!(storage::migrate(&app.db).await.is_err());
    sqlx::query("DROP TABLE __EFMigrationsHistory")
        .execute(&app.db)
        .await
        .unwrap();
    for _ in 0..2 {
        storage::migrate(&app.db).await.unwrap()
    }
    assert_eq!(
        request(router.clone(), "/health/ready", "").await.2["status"],
        "ready"
    );
    sqlx::query("UPDATE _sqlx_migrations SET checksum=x'00'")
        .execute(&app.db)
        .await
        .unwrap();
    assert_eq!(request(router, "/health/ready", "").await.0, 503);
}
#[tokio::test]
async fn p01_i02_development_contract() {
    let app = test_app().await;
    let dev = routes(app.clone(), true);
    let spec = request(dev.clone(), "/openapi/v1.json", "").await.2;
    assert_eq!(spec["paths"].as_object().unwrap().len(), 7);
    assert!(spec["paths"]["/internal/status"]["get"].is_object());
    assert!(spec["components"]["schemas"]["Status"]["properties"]["lastError"].is_object());
    assert_eq!(request(dev, "/scalar/v1", "").await.0, 200);
    for path in ["/scalar/v1", "/openapi/v1.json"] {
        assert_eq!(request(routes(app.clone(), false), path, "").await.0, 404);
    }
}
const STATUS: &str = "/internal/status";
const REQUEUE: &str = "/internal/status/queues/pull-request-deliveries/requeue";
#[tokio::test]
async fn p02_i09_client_cannot_access_status() {
    let (code, _, body) = request(router(test_app().await), STATUS, &"a".repeat(32)).await;
    assert_eq!(code, 403);
    assert_eq!(body["errorCode"], "forbidden");
}
#[tokio::test]
async fn p02_i10_wrong_token_challenge() {
    for token in ["", "wrong"] {
        let (code, headers, body) = request(router(test_app().await), STATUS, token).await;
        assert_eq!(code, 401);
        assert_eq!(headers["www-authenticate"], "Bearer");
        assert_eq!(
            headers["content-type"],
            "application/problem+json; charset=utf-8"
        );
        assert_eq!(body["errorCode"], "unauthenticated");
        assert!(body["traceId"].is_string());
    }
}
#[tokio::test]
async fn p02_i11_authenticated_idempotent_requeue() {
    let app = test_app().await;
    sqlx::query("INSERT INTO queue VALUES ('pull-request-deliveries','test','{}',0,0,'failed',5,0,'error',NULL)").execute(&app.db).await.unwrap();
    let router = router(app);
    assert_eq!(request(router.clone(), REQUEUE, "").await.0, 401);
    let token = "s".repeat(32);
    for n in [1, 0] {
        let (code, _, body) = request(router.clone(), REQUEUE, &token).await;
        assert_eq!(code, 200);
        assert_eq!(
            body,
            json!({"queue":"pull-request-deliveries","requeued":n})
        );
    }
    let (code, _, body) = request(router, "/internal/status/queues/unknown/requeue", &token).await;
    assert_eq!(code, 404);
    assert_eq!(body["errorCode"], "queue_not_found");
}
#[tokio::test]
async fn p02_i12_client_cannot_requeue() {
    assert_eq!(
        request(router(test_app().await), REQUEUE, &"a".repeat(32))
            .await
            .0,
        403
    );
}
#[tokio::test]
async fn p02_i13_status_contract() {
    let (code, _, body) = request(router(test_app().await), STATUS, &"s".repeat(32)).await;
    assert_eq!(code, 200);
    assert_eq!(body["teamMembersConfigured"], 3);
    assert_eq!(body["status"], "available");
    assert_eq!(body["queues"].as_array().unwrap().len(), 9);
    for (index, name) in queue::NAMES.iter().enumerate() {
        assert_eq!(
            body["queues"][index],
            json!({"name":name,"pending":0,"failed":0,"oldestPendingAt":null,"lastSucceededAt":if index<7 {Some("0001-01-01T00:00:00+00:00")}else{None},"lastAttemptedAt":null,"lastError":null})
        );
    }
}
