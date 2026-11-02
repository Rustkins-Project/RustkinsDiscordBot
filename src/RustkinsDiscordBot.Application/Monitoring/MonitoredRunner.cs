namespace RustkinsDiscordBot.Application.Monitoring;

public sealed record MonitoredRunner(string Organization, long Id, string Name, bool Online);
