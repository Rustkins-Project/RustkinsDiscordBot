use super::*;
#[test]
fn p01_u08_team_identity_and_aliases() {
    let mut settings = test_settings();
    settings
        .0
        .insert("AI_CLIENT_1_GITHUB_LOGIN".into(), "BoB".into());
    settings.0.insert(
        "GITHUB__ALLOWEDREPOSITORIES__1".into(),
        "acme/another".into(),
    );
    settings
        .0
        .insert("MONITORING__RUNNERS__0__ORGANIZATION".into(), "acme".into());
    settings
        .0
        .insert("MONITORING__RUNNERS__0__ID".into(), "42".into());
    settings
        .0
        .insert("DISCORD__ENABLEGATEWAY".into(), "False".into());
    let cfg = settings.load().unwrap();
    assert_eq!(cfg.team[1], ("bob".into(), 22));
    assert_eq!(cfg.clients[1].0, "bob");
    assert_eq!(cfg.repositories, ["acme/repo", "acme/another"]);
    assert_eq!(cfg.runners, vec![("acme".into(), 42)]);
    assert!(!cfg.gateway);
    assert_eq!(cfg.retention_days, [90, 7, 30, 90, 0]);
    assert_eq!(
        (
            cfg.reminder_delay_hours,
            cfg.max_reminders,
            cfg.poll_minutes
        ),
        (48, 2, 5)
    );
    assert_eq!(cfg.timezone, chrono_tz::Europe::Paris);
}
#[test]
fn p01_u09_rejects_bad_configurations() {
    for (key, value) in [
        ("TEAM_USER_2_GITHUB_LOGIN", "ALICE"),
        ("TEAM_USER_1_DISCORD_ID", "11"),
        ("AI_CLIENT_0_TOKEN", "tiny"),
        ("AI_CLIENT_1_TOKEN", &"a".repeat(32)),
        ("DISCORD_GUILD_ID", "0"),
        ("ACTIVITY_DIGEST_TIME_ZONE", "no/timezone"),
        ("ACTIVITY_DIGEST_MINUTE", "61"),
        ("MONITORING_RUNNER_POLL_MINUTES", "0"),
        ("RETENTION_QUESTIONS_DAYS", "-1"),
        ("OLLAMA_MODEL_DIGEST", "invalid"),
        ("GITHUB_ALLOWED_REPOSITORY_0", "../repo"),
    ] {
        let mut vars = test_settings();
        vars.0.insert(key.to_owned(), value.to_owned());
        assert!(vars.load().is_err(), "{key}");
    }
}
