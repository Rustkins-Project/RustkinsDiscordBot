namespace RustkinsDiscordBot.Application.Activities.Configuration;

public sealed class ActivityDigestOptions
{
    public const string SectionName = "ActivityDigest";

    public string Repository { get; set; } = "Rustkins-Project/RustkinsActivity";
    public string Branch { get; set; } = "main";
    public int Hour { get; set; } = 9;
    public int Minute { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Paris";
    public int RecentHours { get; set; } = 24;
    public int RetryMinutes { get; set; } = 15;
}
