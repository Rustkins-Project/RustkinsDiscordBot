namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class QueuedJobRow
{
    public string Repository { get; set; } = "";
    public long JobId { get; set; }
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public bool Active { get; set; }
    public int Episode { get; set; }
}
