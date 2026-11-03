namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class DurableQueueCheckpointRow
{
    public string Name { get; set; } = "";
    public DateTimeOffset LastSucceededAt { get; set; }
}
