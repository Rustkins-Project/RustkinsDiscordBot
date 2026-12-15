use anyhow::{Result, ensure};
use sqlx::{
    SqlitePool,
    migrate::Migrator,
    sqlite::{SqliteConnectOptions, SqlitePoolOptions},
};
use std::time::Duration;

static MIGRATIONS: Migrator = sqlx::migrate!();

pub async fn open(file: &str, create: bool) -> Result<SqlitePool> {
    let opts = SqliteConnectOptions::new()
        .filename(file)
        .create_if_missing(create)
        .foreign_keys(true)
        .busy_timeout(Duration::from_secs(5));
    let pool = SqlitePoolOptions::new()
        .max_connections(if file == ":memory:" { 1 } else { 5 })
        .acquire_timeout(Duration::from_secs(3))
        .connect_lazy_with(opts);
    Ok(pool)
}

pub async fn migrate(db: &SqlitePool) -> Result<()> {
    let legacy: bool = sqlx::query_scalar(
        "SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE name='__EFMigrationsHistory')",
    )
    .fetch_one(db)
    .await?;
    ensure!(
        !legacy,
        "Detected a .NET database. Use a separate SQLite file for the Rust bot."
    );
    MIGRATIONS.run(db).await?;
    Ok(())
}

pub async fn ready(db: &SqlitePool) -> bool {
    let rows = sqlx::query_as::<_, (i64, Vec<u8>, bool)>(
        "SELECT version,checksum,success FROM _sqlx_migrations ORDER BY version",
    )
    .fetch_all(db)
    .await;
    let Ok(rows) = rows else { return false };
    rows.len() == MIGRATIONS.iter().count()
        && rows
            .iter()
            .zip(MIGRATIONS.iter())
            .all(|((version, checksum, ok), m)| {
                *ok && *version == m.version && checksum.as_slice() == m.checksum.as_ref()
            })
}
