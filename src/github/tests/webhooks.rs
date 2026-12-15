use super::*;
use wiremock::matchers::header;

#[tokio::test]
async fn p05_i01_permissions_are_permanent_p05_i02_quotas_keep_deadline() {
    let (app, api, _) = fixture().await;
    let reset = chrono::Utc::now().timestamp() + 3600;
    for (url, response) in [
        (
            "access",
            ResponseTemplate::new(403).insert_header("X-RateLimit-Reset", reset.to_string()),
        ),
        (
            "quota",
            ResponseTemplate::new(403)
                .insert_header("X-RateLimit-Remaining", "0")
                .insert_header("X-RateLimit-Reset", reset.to_string())
                .insert_header("Retry-After", "90"),
        ),
        (
            "secondary",
            ResponseTemplate::new(403).set_body_json(json!({"message":"secondary rate limit"})),
        ),
        ("limited", ResponseTemplate::new(429)),
    ] {
        Mock::given(path(url))
            .respond_with(response)
            .mount(&api)
            .await;
    }
    for (url, retry) in [
        ("access", false),
        ("quota", true),
        ("secondary", true),
        ("limited", true),
    ] {
        let now = chrono::Utc::now().timestamp_millis();
        let err = queue::classify(&app.github.get(url).await.unwrap_err());
        assert_eq!(err.retryable, retry);
        match url {
            "access" => assert_eq!(err.retry_at, None),
            "quota" => assert_eq!(err.retry_at, Some(reset * 1000)),
            _ => assert!(err.retry_at.unwrap() >= now + 60000),
        }
    }
}

#[tokio::test]
async fn p05_i03_concurrent_clients_refresh_once_and_cache_without_pem() {
    let (app, api, _) = fixture().await;
    let pem = tempfile::NamedTempFile::new().unwrap();
    // Generate a disposable test key instead of checking a credential into the tree.
    let key = std::process::Command::new("openssl")
        .args(["genrsa", "2048"])
        .output()
        .unwrap();
    assert!(key.status.success());
    std::fs::write(pem.path(), key.stdout).unwrap();
    Mock::given(method("POST"))
        .and(path("/app/installations/2/access_tokens"))
        .and(header("X-GitHub-Api-Version", "2022-11-28"))
        .respond_with(ResponseTemplate::new(201).set_body_json(json!({
            "token":"installation","expires_at":chrono::Utc::now()+chrono::Duration::minutes(10)
        })))
        .expect(1)
        .mount(&api)
        .await;
    Mock::given(method("GET"))
        .and(path("/repos/acme/repo"))
        .and(header("Authorization", "Bearer installation"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({})))
        .expect(3)
        .mount(&api)
        .await;
    let mut cfg = (*app.cfg).clone();
    cfg.private_key = pem.path().to_str().unwrap().into();
    cfg.github_url = api.uri();
    let client = GitHub::new(&cfg);
    let cloned = client.clone();
    tokio::try_join!(client.get("repos/acme/repo"), cloned.get("repos/acme/repo")).unwrap();
    drop(pem);
    cloned.get("repos/acme/repo").await.unwrap();
    let requests = api.received_requests().await.unwrap();
    let jwt = requests[0].headers["authorization"]
        .to_str()
        .unwrap()
        .strip_prefix("Bearer ")
        .unwrap();
    assert_eq!(
        jsonwebtoken::decode_header(jwt).unwrap().alg,
        jsonwebtoken::Algorithm::RS256
    );
}

#[tokio::test]
async fn invalid_webhooks_preserve_public_problem_details() {
    let app = crate::test_app().await;
    let id = Uuid::new_v4().to_string();
    for (valid, delivery, status, title, section) in [
        (false, id.as_str(), 401, "Unauthorized", "15.5.2"),
        (true, "not-a-uuid", 400, "Bad Request", "15.5.1"),
        (true, id.as_str(), 400, "Bad Request", "15.5.1"),
    ] {
        let response = webhook_response(&app, "pull_request", delivery, "{".into(), valid).await;
        assert_eq!(response.status().as_u16(), status);
        assert_eq!(
            response.headers()["content-type"],
            "application/problem+json; charset=utf-8"
        );
        assert!(!response.headers().contains_key("www-authenticate"));
        let bytes = axum::body::to_bytes(response.into_body(), 4096)
            .await
            .unwrap();
        let mut body: Value = serde_json::from_slice(&bytes).unwrap();
        let trace = body.as_object_mut().unwrap().remove("traceId").unwrap();
        assert!(!trace.as_str().unwrap().is_empty());
        assert_eq!(
            body,
            json!({
                "type": format!("https://tools.ietf.org/html/rfc9110#section-{section}"),
                "status": status,
                "title": title,
            })
        );
    }
}

#[tokio::test]
async fn p05_i04_signed_delivery_p06_i03_multi_pr_dedup_survives_reopen() {
    let (mut app, _, _) = fixture().await;
    let file = tempfile::NamedTempFile::new().unwrap();
    let path = file.path().to_str().unwrap();
    app.db = crate::storage::open(path, true).await.unwrap();
    crate::storage::migrate(&app.db).await.unwrap();
    let id = Uuid::new_v4().to_string();
    let body = json!({"repository":{"id":42,"full_name":"ACME/REPO"},"check_suite":{
        "pull_requests":[{"number":7},{"number":8},{"number":7}]
    }})
    .to_string();
    assert_eq!(
        webhook(&app, "check_suite", &id, body.clone(), false).await,
        401
    );
    assert_eq!(
        webhook(&app, "check_suite", "invalid", body.clone(), true).await,
        400
    );
    assert_eq!(
        webhook(&app, "check_suite", &id, "{".into(), true).await,
        400
    );
    assert_eq!(
        webhook(&app, "check_suite", &id, " ".repeat(1_048_577), true).await,
        413
    );
    assert_eq!(webhook(&app, "ping", &id, "{".into(), true).await, 204);
    assert_eq!(
        webhook(&app, "check_suite", &id, body.clone(), true).await,
        202
    );
    app.db.close().await;
    app.db = crate::storage::open(path, false).await.unwrap();
    assert_eq!(webhook(&app, "check_suite", &id, body, true).await, 200);
    assert_eq!(queue_count(&app, DELIVERIES, "pending").await, 2);
    let mut data = json!({"repository":{"id":42,"full_name":"acme/repo"},"issue":{"number":4},"check_run":{"pull_requests":[]}});
    assert_eq!(send(&app, "issue_comment", &data).await, 204);
    assert_eq!(send(&app, "check_run", &data).await, 204);
    data["issue"]["pull_request"] = json!({});
    assert_eq!(send(&app, "issue_comment", &data).await, 202);
    data["pull_request"] = json!({"number":5});
    for event in [
        "pull_request",
        "pull_request_review",
        "pull_request_review_comment",
    ] {
        assert_eq!(send(&app, event, &data).await, 202);
    }
}

#[tokio::test]
async fn p05_i05_only_completed_allowed_workflows_are_queued() {
    let (app, _, _) = fixture().await;
    let mut data = run(1, 2, "failure");
    let id = Uuid::new_v4().to_string();
    for status in [202, 200] {
        assert_eq!(
            webhook(&app, "workflow_run", &id, data.to_string(), true).await,
            status
        );
    }
    assert_eq!(
        send(&app, "workflow_run", &run(1, 1, "timed_out")).await,
        204
    );
    data["action"] = json!("in_progress");
    assert_eq!(send(&app, "workflow_run", &data).await, 204);
    data["action"] = json!("completed");
    data["repository"]["full_name"] = json!("some/other");
    assert_eq!(send(&app, "workflow_run", &data).await, 204);
    data["repository"]["full_name"] = json!("acme/repo");
    data["workflow_run"]["pull_requests"] = json!([{"number":7},{"number":8}]);
    assert_eq!(send(&app, "workflow_run", &data).await, 202);
    let mut keys: Vec<String> =
        sqlx::query_scalar("SELECT json_extract(payload,'$.ref_key') FROM queue WHERE name=?")
            .bind(RUNS)
            .fetch_all(&app.db)
            .await
            .unwrap();
    keys.sort();
    assert_eq!(keys, ["branch:main", "pr:7"]);
}
