namespace RustkinsDiscordBot.Api.Configuration;

public sealed class PullRequestOptions
{
    public const string SectionName = "PullRequests";
    public int ReminderDelayHours { get; set; } = 48;
    public int ReminderIntervalHours { get; set; } = 48;
    public int MaxAutomaticReminders { get; set; } = 2;
}
