namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class PrReminderRow
{
    public long RepositoryId { get; set; }
    public int Number { get; set; }
    public int Ordinal { get; set; }
    public DateTimeOffset ReservedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = DurableQueueState.Pending.ToValue();
}
