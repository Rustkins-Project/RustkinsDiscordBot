#[derive(Clone)]
pub struct Config {
    pub bot_token: String,
    pub guild: u64,
    pub gateway: bool,
    pub pr_forum: u64,
    pub questions_forum: u64,
    pub ci_forum: u64,
    pub infra_forum: u64,
    pub activity_forum: u64,
    pub team: Vec<(String, u64)>,
    pub service_token: String,
    pub clients: Vec<(String, String)>,
    pub max_questions: u32,
    pub app_id: u64,
    pub installation_id: u64,
    pub private_key: String,
    pub webhook_secret: String,
    pub repositories: Vec<String>,
    pub github_url: String,
    pub reminder_delay_hours: i64,
    pub reminder_interval_hours: i64,
    pub max_reminders: i64,
    pub runners: Vec<(String, u64)>,
    pub poll_minutes: i64,
    pub offline_checks: i64,
    pub queued_minutes: i64,
    pub notify_resolution: bool,
    pub activity_repo: String,
    pub activity_branch: String,
    pub hour: u32,
    pub minute: u32,
    pub timezone: chrono_tz::Tz,
    pub recent_hours: i64,
    pub retry_minutes: i64,
    pub summary_enabled: bool,
    pub max_input: usize,
    pub ollama_url: String,
    pub model: String,
    pub digest: String,
    pub timeout_seconds: u64,
    pub max_output: u32,
    pub retention_days: [i64; 5],
}

use anyhow::{Context, Result, ensure};
use std::collections::{BTreeSet, HashMap, HashSet};

pub const DEFAULT_DIGEST: &str =
    "sha256:359d7dd4bcdab3d86b87d73ac27966f4dbb9f5efdfcc75d34a8764a09474fae7";

/// Accept both the deployed hierarchical keys and the shorter Compose aliases.
pub struct Settings(HashMap<String, String>);

impl Settings {
    pub fn from_env() -> Self {
        Self::new(
            std::env::vars_os()
                .filter_map(|(k, v)| Some((k.into_string().ok()?, v.into_string().ok()?))),
        )
    }
    fn new(vars: impl IntoIterator<Item = (String, String)>) -> Self {
        Self(
            vars.into_iter()
                .map(|(k, v)| (k.to_ascii_uppercase(), v))
                .collect(),
        )
    }
    fn value(&self, key: &str, alias: &str, default: &str) -> String {
        self.0
            .get(&key.to_ascii_uppercase())
            .or_else(|| self.0.get(alias))
            .cloned()
            .unwrap_or_else(|| default.to_owned())
    }
    fn required(&self, key: &str, alias: &str) -> Result<String> {
        let v = self.value(key, alias, "");
        ensure!(!v.trim().is_empty(), "{key} is required");
        Ok(v)
    }
    fn number<T: std::str::FromStr>(&self, key: &str, alias: &str, default: &str) -> Result<T> {
        self.value(key, alias, default)
            .parse()
            .ok()
            .with_context(|| format!("Invalid number for {key}"))
    }
    fn flag(&self, key: &str, alias: &str, default: bool) -> Result<bool> {
        self.value(key, alias, if default { "true" } else { "false" })
            .to_ascii_lowercase()
            .parse()
            .with_context(|| format!("Invalid boolean for {key}"))
    }
    fn indices(&self, group: &str, alias: &str) -> BTreeSet<usize> {
        let prefix = format!("{}__", group.to_ascii_uppercase());
        self.0
            .keys()
            .filter_map(|key| {
                let suffix = key
                    .strip_prefix(&prefix)
                    .or_else(|| key.strip_prefix(alias))?;
                suffix.split('_').next()?.parse().ok()
            })
            .collect()
    }
    pub fn db_path(&self) -> Result<String> {
        let raw = self.value("ConnectionStrings__BotDb", "BOT_DB", "bot.db");
        let s = raw.trim();
        let file = match s.split_once('=') {
            Some((k, v))
                if k.trim().eq_ignore_ascii_case("Data Source")
                    || k.trim().eq_ignore_ascii_case("DataSource")
                    || k.trim().eq_ignore_ascii_case("Filename") =>
            {
                v.trim()
            }
            _ => s,
        };
        ensure!(
            !file.is_empty() && !file.contains(';'),
            "Expected a SQLite file path or Data Source=<path>"
        );
        Ok(file.to_owned())
    }
    pub fn load(&self) -> Result<Config> {
        let mut team = Vec::new();
        for i in self.indices("Team__Users", "TEAM_USER_") {
            let login = self.required(
                &format!("Team__Users__{i}__GitHubLogin"),
                &format!("TEAM_USER_{i}_GITHUB_LOGIN"),
            )?;
            let id = self.number(
                &format!("Team__Users__{i}__DiscordId"),
                &format!("TEAM_USER_{i}_DISCORD_ID"),
                "",
            )?;
            ensure!(
                id != 0
                    && !team
                        .iter()
                        .any(|(l, d): &(String, u64)| l.eq_ignore_ascii_case(&login) || *d == id),
                "Invalid or duplicate team member"
            );
            team.push((login, id));
        }
        ensure!(team.len() == 3, "Exactly three team members are required");
        let service_token =
            self.required("InternalApi__ServiceToken", "INTERNAL_API_SERVICE_TOKEN")?;
        ensure!(
            service_token.encode_utf16().count() >= 32,
            "Service token too short"
        );
        let mut clients = Vec::new();
        for i in self.indices("InternalApi__Clients", "AI_CLIENT_") {
            let login = self.required(
                &format!("InternalApi__Clients__{i}__GitHubLogin"),
                &format!("AI_CLIENT_{i}_GITHUB_LOGIN"),
            )?;
            let token = self.required(
                &format!("InternalApi__Clients__{i}__Token"),
                &format!("AI_CLIENT_{i}_TOKEN"),
            )?;
            ensure!(
                token.encode_utf16().count() >= 32
                    && token != service_token
                    && !clients.iter().any(|(_, t)| *t == token),
                "Invalid or duplicate token for client {i}"
            );
            let member = team
                .iter()
                .find(|(name, _)| name.eq_ignore_ascii_case(&login))
                .context("Unknown AI client login")?;
            clients.push((member.0.clone(), token));
        }
        ensure!(!clients.is_empty(), "An AI client is required");
        let mut repositories = Vec::new();
        for i in self.indices("GitHub__AllowedRepositories", "GITHUB_ALLOWED_REPOSITORY_") {
            repositories.push(self.required(
                &format!("GitHub__AllowedRepositories__{i}"),
                &format!("GITHUB_ALLOWED_REPOSITORY_{i}"),
            )?);
        }
        let mut runners = Vec::new();
        let mut seen = HashSet::new();
        for i in self.indices("Monitoring__Runners", "MONITORING_RUNNER_") {
            let org = self.required(
                &format!("Monitoring__Runners__{i}__Organization"),
                &format!("MONITORING_RUNNER_{i}_ORGANIZATION"),
            )?;
            let id = self.number(
                &format!("Monitoring__Runners__{i}__Id"),
                &format!("MONITORING_RUNNER_{i}_ID"),
                "",
            )?;
            ensure!(
                id != 0
                    && org.bytes().all(|c| c.is_ascii_alphanumeric() || c == b'-')
                    && seen.insert((org.to_ascii_lowercase(), id)),
                "Invalid or duplicate runner"
            );
            runners.push((org, id));
        }
        let config = Config {
            team,
            clients,
            service_token,
            repositories,
            runners,
            bot_token: self.required("Discord__BotToken", "DISCORD_BOT_TOKEN")?,
            guild: self.number("Discord__GuildId", "DISCORD_GUILD_ID", "")?,
            gateway: self.flag("Discord__EnableGateway", "DISCORD_ENABLE_GATEWAY", true)?,
            pr_forum: self.number(
                "Discord__Channels__PullRequests",
                "DISCORD_PULL_REQUESTS_CHANNEL_ID",
                "",
            )?,
            questions_forum: self.number(
                "Discord__Channels__AgentQuestions",
                "DISCORD_AGENT_QUESTIONS_CHANNEL_ID",
                "",
            )?,
            ci_forum: self.number(
                "Discord__Channels__CiAlerts",
                "DISCORD_CI_ALERTS_CHANNEL_ID",
                "",
            )?,
            infra_forum: self.number(
                "Discord__Channels__Infrastructure",
                "DISCORD_INFRASTRUCTURE_CHANNEL_ID",
                "",
            )?,
            activity_forum: self.number(
                "Discord__Channels__Activities",
                "DISCORD_ACTIVITIES_CHANNEL_ID",
                "",
            )?,
            max_questions: self.number(
                "InternalApi__MaxQuestionsPerHour",
                "AI_QUESTIONS_MAX_PER_HOUR",
                "20",
            )?,
            app_id: self.number("GitHub__AppId", "GITHUB_APP_ID", "")?,
            installation_id: self.number("GitHub__InstallationId", "GITHUB_INSTALLATION_ID", "")?,
            private_key: self.required("GitHub__PrivateKeyPath", "GITHUB_PRIVATE_KEY_FILE")?,
            webhook_secret: self.required("GitHub__WebhookSecret", "GITHUB_WEBHOOK_SECRET")?,
            github_url: "https://api.github.com".into(),
            reminder_delay_hours: self.number(
                "PullRequests__ReminderDelayHours",
                "PULL_REQUEST_REMINDER_DELAY_HOURS",
                "48",
            )?,
            reminder_interval_hours: self.number(
                "PullRequests__ReminderIntervalHours",
                "PULL_REQUEST_REMINDER_INTERVAL_HOURS",
                "48",
            )?,
            max_reminders: self.number(
                "PullRequests__MaxAutomaticReminders",
                "PULL_REQUEST_MAX_AUTOMATIC_REMINDERS",
                "2",
            )?,
            poll_minutes: self.number(
                "Monitoring__RunnerPollMinutes",
                "MONITORING_RUNNER_POLL_MINUTES",
                "5",
            )?,
            offline_checks: self.number(
                "Monitoring__RunnerOfflineConsecutiveChecks",
                "MONITORING_RUNNER_OFFLINE_CONSECUTIVE_CHECKS",
                "2",
            )?,
            queued_minutes: self.number(
                "Monitoring__QueuedJobThresholdMinutes",
                "MONITORING_QUEUED_JOB_THRESHOLD_MINUTES",
                "20",
            )?,
            notify_resolution: self.flag(
                "Monitoring__NotifyQueuedJobResolution",
                "MONITORING_NOTIFY_QUEUED_JOB_RESOLUTION",
                false,
            )?,
            activity_repo: self.value(
                "ActivityDigest__Repository",
                "ACTIVITY_DIGEST_REPOSITORY",
                "Rustkins-Project/RustkinsActivity",
            ),
            activity_branch: self.value("ActivityDigest__Branch", "ACTIVITY_DIGEST_BRANCH", "main"),
            hour: self.number("ActivityDigest__Hour", "ACTIVITY_DIGEST_HOUR", "9")?,
            minute: self.number("ActivityDigest__Minute", "ACTIVITY_DIGEST_MINUTE", "0")?,
            timezone: self
                .value(
                    "ActivityDigest__TimeZoneId",
                    "ACTIVITY_DIGEST_TIME_ZONE",
                    "Europe/Paris",
                )
                .parse()
                .context("Unknown timezone")?,
            recent_hours: self.number(
                "ActivityDigest__RecentHours",
                "ACTIVITY_DIGEST_RECENT_HOURS",
                "24",
            )?,
            retry_minutes: self.number(
                "ActivityDigest__RetryMinutes",
                "ACTIVITY_DIGEST_RETRY_MINUTES",
                "15",
            )?,
            summary_enabled: self.flag(
                "ActivitySummary__Enabled",
                "ACTIVITY_SUMMARY_ENABLED",
                true,
            )?,
            max_input: self.number(
                "ActivitySummary__MaxInputCharacters",
                "ACTIVITY_SUMMARY_MAX_INPUT_CHARACTERS",
                "16000",
            )?,
            ollama_url: self
                .value(
                    "ActivitySummary__Ollama__BaseAddress",
                    "OLLAMA_HOST",
                    "http://localhost:11434",
                )
                .trim_end_matches('/')
                .into(),
            model: self.value("ActivitySummary__Ollama__Model", "OLLAMA_MODEL", "qwen3:4b"),
            digest: self.value(
                "ActivitySummary__Ollama__ExpectedDigest",
                "OLLAMA_MODEL_DIGEST",
                DEFAULT_DIGEST,
            ),
            timeout_seconds: self.number(
                "ActivitySummary__Ollama__TimeoutSeconds",
                "OLLAMA_TIMEOUT_SECONDS",
                "360",
            )?,
            max_output: self.number(
                "ActivitySummary__Ollama__MaxOutputTokens",
                "OLLAMA_MAX_OUTPUT_TOKENS",
                "1200",
            )?,
            retention_days: [
                self.number("Retention__ClosedPrDays", "RETENTION_CLOSED_PR_DAYS", "90")?,
                self.number(
                    "Retention__WebhookDeliveryDays",
                    "RETENTION_WEBHOOK_DELIVERY_DAYS",
                    "7",
                )?,
                self.number(
                    "Retention__NotificationHistoryDays",
                    "RETENTION_NOTIFICATION_HISTORY_DAYS",
                    "30",
                )?,
                self.number("Retention__AuditDays", "RETENTION_AUDIT_DAYS", "90")?,
                self.number("Retention__QuestionsDays", "RETENTION_QUESTIONS_DAYS", "0")?,
            ],
        };
        let provider = self.value(
            "ActivitySummary__Provider",
            "ACTIVITY_SUMMARY_PROVIDER",
            "ollama",
        );
        ensure!(
            !config.summary_enabled || provider.eq_ignore_ascii_case("ollama"),
            "Unsupported activity provider"
        );
        config.validate()?;
        Ok(config)
    }
}
impl Config {
    fn validate(&self) -> Result<()> {
        ensure!(
            ![
                self.guild,
                self.pr_forum,
                self.questions_forum,
                self.ci_forum,
                self.infra_forum,
                self.activity_forum,
                self.app_id,
                self.installation_id
            ]
            .contains(&0),
            "Invalid Discord or GitHub ID"
        );
        ensure!(
            !self.repositories.is_empty(),
            "At least one repository is required"
        );
        for repo in self.repositories.iter().chain([&self.activity_repo]) {
            ensure!(
                repo.split('/').count() == 2
                    && repo.split('/').all(|s| !matches!(s, "" | "." | "..")
                        && s.bytes()
                            .all(|c| c.is_ascii_alphanumeric() || b"._-".contains(&c))),
                "Invalid repository path"
            );
        }
        ensure!(
            self.max_questions > 0
                && self.max_reminders >= 0
                && [
                    self.reminder_delay_hours,
                    self.reminder_interval_hours,
                    self.poll_minutes,
                    self.offline_checks,
                    self.queued_minutes
                ]
                .iter()
                .all(|v| (1..=i32::MAX as i64).contains(v)),
            "Invalid limits or intervals"
        );
        ensure!(
            self.retention_days
                .iter()
                .enumerate()
                .all(|(i, d)| *d >= i64::from(i != 4) && *d <= i32::MAX as i64),
            "Invalid retention period"
        );
        ensure!(
            self.hour < 24
                && self.minute < 60
                && (1..=168).contains(&self.recent_hours)
                && (1..=60).contains(&self.retry_minutes)
                && !self.activity_branch.trim().is_empty(),
            "Invalid daily activity schedule"
        );
        ensure!(
            (2000..=100000).contains(&self.max_input),
            "Invalid summary input size"
        );
        if self.summary_enabled {
            let url = url::Url::parse(&self.ollama_url).context("Invalid Ollama URL")?;
            let lower = self.digest.to_ascii_lowercase();
            let hash = lower.strip_prefix("sha256:").unwrap_or(&lower);
            ensure!(
                matches!(url.scheme(), "http" | "https")
                    && !self.model.trim().is_empty()
                    && hash.len() == 64
                    && hash.bytes().all(|b| b.is_ascii_hexdigit())
                    && (1..=600).contains(&self.timeout_seconds)
                    && (100..=2000).contains(&self.max_output),
                "Invalid Ollama configuration"
            );
        }
        Ok(())
    }
}

#[cfg(test)]
pub fn test_settings() -> Settings {
    let mut vars = vec![
        ("DISCORD_BOT_TOKEN", "offline"),
        ("DISCORD_GUILD_ID", "1"),
        ("DISCORD_PULL_REQUESTS_CHANNEL_ID", "101"),
        ("DISCORD_AGENT_QUESTIONS_CHANNEL_ID", "102"),
        ("DISCORD_CI_ALERTS_CHANNEL_ID", "103"),
        ("DISCORD_INFRASTRUCTURE_CHANNEL_ID", "104"),
        ("DISCORD_ACTIVITIES_CHANNEL_ID", "105"),
        ("GITHUB_APP_ID", "1"),
        ("GITHUB_INSTALLATION_ID", "2"),
        ("GITHUB_ALLOWED_REPOSITORY_0", "acme/repo"),
        ("GITHUB_PRIVATE_KEY_FILE", "unused.pem"),
        ("GITHUB_WEBHOOK_SECRET", "test-secret"),
        ("TEAM_USER_0_GITHUB_LOGIN", "alice"),
        ("TEAM_USER_0_DISCORD_ID", "11"),
        ("TEAM_USER_1_GITHUB_LOGIN", "bob"),
        ("TEAM_USER_1_DISCORD_ID", "22"),
        ("TEAM_USER_2_GITHUB_LOGIN", "carol"),
        ("TEAM_USER_2_DISCORD_ID", "33"),
        ("AI_CLIENT_0_GITHUB_LOGIN", "alice"),
        ("AI_CLIENT_1_GITHUB_LOGIN", "bob"),
    ]
    .into_iter()
    .map(|(k, v)| (k.into(), v.into()))
    .collect::<Vec<_>>();
    vars.extend([
        ("AI_CLIENT_0_TOKEN".into(), "a".repeat(32)),
        ("AI_CLIENT_1_TOKEN".into(), "b".repeat(32)),
        ("INTERNAL_API_SERVICE_TOKEN".into(), "s".repeat(32)),
    ]);
    Settings::new(vars)
}

#[cfg(test)]
mod tests;
