namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class GitHubDeliveryRow
{
    public Guid Id { get; set; }
    public string EventName { get; set; } = "";
    public long RepositoryId { get; set; }
    public string Repository { get; set; } = "";
    public int Number { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = DurableQueueState.Pending.ToValue();
    public string? LastError { get; set; }
}
