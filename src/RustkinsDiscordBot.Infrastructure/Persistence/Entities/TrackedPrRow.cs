namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class TrackedPrRow
{
    public long RepositoryId { get; set; }
    public string Repository { get; set; } = "";
    public int Number { get; set; }
    public long? DiscordChannelId { get; set; }
    public long? DiscordMessageId { get; set; }
    public string State { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset? LastRemindedAt { get; set; }
    public int ReminderCount { get; set; }
}
