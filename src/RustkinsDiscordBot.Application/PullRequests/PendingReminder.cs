namespace RustkinsDiscordBot.Application.PullRequests;

public sealed record PendingReminder(PullRequestKey Key, int Ordinal);
