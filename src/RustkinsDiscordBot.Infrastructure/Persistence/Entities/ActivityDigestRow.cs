namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class ActivityDigestRow
{
    public string ReportDate { get; set; } = "";
    public string PayloadJson { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? SummaryJson { get; set; }
    public DateTimeOffset? SummaryPublishedAt { get; set; }
}
