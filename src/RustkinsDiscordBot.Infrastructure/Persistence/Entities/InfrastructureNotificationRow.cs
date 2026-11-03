namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class InfrastructureNotificationRow
{
    public Guid Id { get; set; }
    public string Subject { get; set; } = "";
    public int Episode { get; set; }
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = DurableQueueState.Pending.ToValue();
    public string? LastError { get; set; }
}
