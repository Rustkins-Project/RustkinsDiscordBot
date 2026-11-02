namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class AuditEventRow
{
    public Guid Id { get; set; }
    public long ActorDiscordId { get; set; }
    public string Action { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
}
