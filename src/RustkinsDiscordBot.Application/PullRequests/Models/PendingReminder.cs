namespace RustkinsDiscordBot.Application.PullRequests.Models;

public sealed record PendingReminder(PullRequestKey Key, int Ordinal);
