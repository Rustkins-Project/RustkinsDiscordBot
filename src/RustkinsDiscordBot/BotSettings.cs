using System.Globalization;

namespace RustkinsDiscordBot;

public sealed class BotSettings
{
    public required DiscordSettings Discord { get; init; }
    public required InternalApiSettings InternalApi { get; init; }
    public required TeamSettings Team { get; init; }
    public PullRequestSettings PullRequests { get; init; } = new();
    public MonitoringSettings Monitoring { get; init; } = new();
    public RetentionSettings Retention { get; init; } = new();

    public static BotSettings FromConfiguration(IConfiguration configuration)
    {
        var settings =
            configuration.Get<BotSettings>()
            ?? throw new InvalidOperationException("Bot configuration is required.");
        settings.Validate();
        return settings;
    }

    public void Validate()
    {
        if (
            Discord is null
            || Discord.Channels is null
            || InternalApi is null
            || Team is null
            || Team.Users is null
        )
            throw new InvalidOperationException(
                "Discord, InternalApi and Team configuration is required."
            );
        Require(Discord.BotToken, "Discord:BotToken");
        RequireSnowflake(Discord.GuildId, "Discord:GuildId");
        RequireSnowflake(Discord.Channels.PullRequests, "Discord:Channels:PullRequests");
        RequireSnowflake(Discord.Channels.AgentQuestions, "Discord:Channels:AgentQuestions");
        RequireSnowflake(Discord.Channels.CiAlerts, "Discord:Channels:CiAlerts");
        RequireSnowflake(Discord.Channels.Infrastructure, "Discord:Channels:Infrastructure");
        if (InternalApi.ServiceToken.Length < 32)
            throw new InvalidOperationException(
                "InternalApi:ServiceToken must contain at least 32 characters."
            );
        if (Team.Users.Count != 3)
            throw new InvalidOperationException("Team:Users must contain the three developers.");

        var discordIds = new HashSet<string>(StringComparer.Ordinal);
        var githubLogins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var user in Team.Users)
        {
            RequireSnowflake(user.DiscordId, "Team:Users:DiscordId");
            Require(user.GitHubLogin, "Team:Users:GitHubLogin");
            if (!discordIds.Add(user.DiscordId) || !githubLogins.Add(user.GitHubLogin))
                throw new InvalidOperationException("Team user identities must be unique.");
        }
        if (
            PullRequests.ReminderDelayHours <= 0
            || PullRequests.ReminderIntervalHours <= 0
            || PullRequests.MaxAutomaticReminders < 0
        )
            throw new InvalidOperationException("PullRequests reminder settings are invalid.");
        if (
            Monitoring.RunnerPollMinutes <= 0
            || Monitoring.RunnerOfflineConsecutiveChecks <= 0
            || Monitoring.QueuedJobThresholdMinutes <= 0
        )
            throw new InvalidOperationException("Monitoring thresholds must be positive.");
        if (
            Retention.ClosedPrDays < 0
            || Retention.WebhookDeliveryDays < 0
            || Retention.NotificationHistoryDays < 0
            || Retention.AuditDays < 0
            || Retention.QuestionsDays < 0
        )
            throw new InvalidOperationException("Retention durations cannot be negative.");
    }

    private static void Require(string? value, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"{key} is required.");
    }

    private static void RequireSnowflake(string? value, string key)
    {
        if (
            !ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || id == 0
        )
            throw new InvalidOperationException($"{key} must be a Discord snowflake.");
    }
}

public sealed class DiscordSettings
{
    public string BotToken { get; init; } = "";
    public string GuildId { get; init; } = "";
    public bool EnableGateway { get; init; } = true;
    public DiscordChannels Channels { get; init; } = new();
}

public sealed class DiscordChannels
{
    public string PullRequests { get; init; } = "";
    public string AgentQuestions { get; init; } = "";
    public string CiAlerts { get; init; } = "";
    public string Infrastructure { get; init; } = "";
}

public sealed class InternalApiSettings
{
    public string ServiceToken { get; init; } = "";
}

public sealed class TeamSettings
{
    public List<TeamUserSettings> Users { get; init; } = [];
}

public sealed class TeamUserSettings
{
    public string DiscordId { get; init; } = "";
    public string GitHubLogin { get; init; } = "";
}

public sealed class PullRequestSettings
{
    public int ReminderDelayHours { get; init; } = 48;
    public int ReminderIntervalHours { get; init; } = 48;
    public int MaxAutomaticReminders { get; init; } = 2;
}

public sealed class MonitoringSettings
{
    public int RunnerPollMinutes { get; init; } = 5;
    public int RunnerOfflineConsecutiveChecks { get; init; } = 2;
    public int QueuedJobThresholdMinutes { get; init; } = 20;
}

public sealed class RetentionSettings
{
    public int ClosedPrDays { get; init; } = 90;
    public int WebhookDeliveryDays { get; init; } = 7;
    public int NotificationHistoryDays { get; init; } = 30;
    public int AuditDays { get; init; } = 90;
    public int QuestionsDays { get; init; } = 0;
}
