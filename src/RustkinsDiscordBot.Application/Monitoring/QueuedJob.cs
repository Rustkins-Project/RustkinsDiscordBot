namespace RustkinsDiscordBot.Application.Monitoring;

public sealed record QueuedJob(long Id, string Repository, string Name, string Url);
