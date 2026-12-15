use anyhow::{Context, Result, bail};
use clap::Parser;
use rustkins_discord_bot::{
    App, activity, config::Settings, discord, github, http, questions, queue, retention, storage,
};
use std::time::Duration;
use tokio::{task::JoinSet, time::MissedTickBehavior};
use tokio_util::sync::CancellationToken;

#[derive(Parser)]
#[command(version, about = "Rustkins Discord bot")]
struct Cli {
    #[arg(long, group = "mode")]
    migrate: bool,
    #[arg(long, group = "mode")]
    health_check: bool,
    #[arg(long, group = "mode")]
    provision_ollama_model: bool,
}

async fn health_check(url: &str) -> Result<()> {
    let response = reqwest::Client::builder()
        .timeout(Duration::from_secs(4))
        .build()?
        .get(url)
        .send()
        .await?;
    if !response.status().is_success() {
        bail!("Bot is not ready")
    }
    Ok(())
}

#[tokio::main]
async fn main() -> Result<()> {
    let cli = Cli::parse();
    tracing_subscriber::fmt()
        .json()
        .with_env_filter(
            tracing_subscriber::EnvFilter::try_from_default_env()
                .unwrap_or_else(|_| "warn,rustkins_discord_bot=info".into()),
        )
        .init();
    if cli.health_check {
        return health_check("http://127.0.0.1:8080/health/ready").await;
    }
    if cli.provision_ollama_model {
        return activity::provision().await;
    }
    let settings = Settings::from_env();
    let db = storage::open(&settings.db_path()?, cli.migrate).await?;
    if cli.migrate {
        storage::migrate(&db).await?;
        db.close().await;
        return Ok(());
    }
    let app = App::new(db, settings.load()?)?;
    serve(app).await
}

async fn shutdown() {
    #[cfg(unix)]
    {
        let mut term = tokio::signal::unix::signal(tokio::signal::unix::SignalKind::terminate())
            .expect("install SIGTERM listener");
        tokio::select! { _=term.recv()=>{}, _=tokio::signal::ctrl_c()=>{} }
    }
    #[cfg(not(unix))]
    {
        let _ = tokio::signal::ctrl_c().await;
    }
}

async fn serve(app: App) -> Result<()> {
    let address = std::env::var("RUSTKINS_LISTEN").unwrap_or_else(|_| "127.0.0.1:8080".into());
    let listener = tokio::net::TcpListener::bind(&address)
        .await
        .context("bind API")?;
    let stop = CancellationToken::new();
    let mut tasks = JoinSet::new();
    let routes = http::router(app.clone());
    let shutdown_http = stop.clone();
    tasks.spawn(async move {
        axum::serve(listener, routes)
            .with_graceful_shutdown(shutdown_http.cancelled_owned())
            .await
            .context("serve API")
    });
    tracing::info!(%address,"HTTP server listening");
    // A missing migration leaves health checks available without processing any work.
    while !storage::ready(&app.db).await {
        tracing::warn!("SQLite unavailable or migration missing");
        tokio::select! {
            _=shutdown()=>return Ok(()),
            _=tokio::time::sleep(Duration::from_secs(5))=>{},
            _=tasks.join_next()=>bail!("HTTP server stopped"),
        }
    }
    macro_rules! worker {
        ($name:literal,$seconds:expr,$cycle:path)=>{
            {
                let state=app.clone();
                let period=Duration::from_secs($seconds);
                let cancel=stop.clone();
                tasks.spawn(async move{
                    let mut timer=tokio::time::interval(period);
                    timer.set_missed_tick_behavior(MissedTickBehavior::Skip);
                    loop{
                        tokio::select!{
                            biased;
                            _=cancel.cancelled()=>return Ok(()),
                            _=timer.tick()=>{
                                if let Err(error)=$cycle(&state).await{
                                    tracing::error!(worker=$name,code=queue::classify(&error).code,"cycle failed");
                                }
                            }
                        }
                    }
                });
            }
        }
    }
    worker!("pull_requests", 30, github::pull_requests);
    worker!("questions", 10, questions::cycle);
    worker!("workflows", 10, github::workflows);
    worker!(
        "monitoring",
        app.cfg.poll_minutes as u64 * 60,
        github::monitoring
    );
    worker!("activity", 60, activity::cycle);
    worker!("retention", 86_400, retention::cycle);
    if app.cfg.gateway {
        let cancel = stop.clone();
        let state = app.clone();
        tasks.spawn(async move {
            tokio::select! {
                _=cancel.cancelled()=>Ok(()),
                _=discord::gateway(state)=>anyhow::bail!("Discord gateway stopped"),
            }
        });
    }
    let result = tokio::select! {
        _=shutdown()=>Ok(()),
        result=tasks.join_next()=>match result{
            Some(Ok(Err(e)))=>Err(e),
            _=>Err(anyhow::anyhow!("A background task stopped unexpectedly")),
        }
    };
    stop.cancel();
    if tokio::time::timeout(Duration::from_secs(8), async {
        while tasks.join_next().await.is_some() {}
    })
    .await
    .is_err()
    {
        tasks.shutdown().await;
    }
    app.db.close().await;
    result
}

#[cfg(test)]
mod tests {
    use super::*;
    use wiremock::{Mock, MockServer, ResponseTemplate, matchers::path};
    async fn probe(code: u16) -> Result<()> {
        let server = MockServer::start().await;
        Mock::given(path("/health/ready"))
            .respond_with(ResponseTemplate::new(code))
            .expect(1)
            .mount(&server)
            .await;
        health_check(&format!("{}/health/ready", server.uri())).await
    }
    #[tokio::test]
    async fn p01_u06_failed_probe() {
        assert!(probe(503).await.is_err())
    }
    #[tokio::test]
    async fn p01_u07_successful_probe() {
        probe(200).await.unwrap()
    }
}
