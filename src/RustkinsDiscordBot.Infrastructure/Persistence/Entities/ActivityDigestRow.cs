namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class ActivityDigestRow
{
    public string ReportDate { get; set; } = "";
    public string PayloadJson { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string PublicationState { get; set; } = "pending";
    public int PublicationAttempts { get; set; }
    public DateTimeOffset? PublicationLastAttemptedAt { get; set; }
    public DateTimeOffset? PublicationNextAttemptAt { get; set; }
    public string? PublicationError { get; set; }
    public string? SummaryJson { get; set; }
    public DateTimeOffset? SummaryPublishedAt { get; set; }
    public string SummaryState { get; set; } = "none";
    public int SummaryAttempts { get; set; }
    public DateTimeOffset? SummaryLastAttemptedAt { get; set; }
    public DateTimeOffset? SummaryNextAttemptAt { get; set; }
    public string? SummaryError { get; set; }
}
