namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class MonitoredRunnerRow
{
    public string Organization { get; set; } = "";
    public long RunnerId { get; set; }
    public string Name { get; set; } = "";
    public bool Offline { get; set; }
    public int ConsecutiveOffline { get; set; }
    public int Episode { get; set; }
}
