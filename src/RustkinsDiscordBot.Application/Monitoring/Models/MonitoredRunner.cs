namespace RustkinsDiscordBot.Application.Monitoring.Models;

public sealed record MonitoredRunner(string Organization, long Id, string Name, bool Online);
