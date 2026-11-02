namespace RustkinsDiscordBot.Application.Monitoring.Models;

public sealed record QueuedJob(long Id, string Repository, string Name, string Url);
