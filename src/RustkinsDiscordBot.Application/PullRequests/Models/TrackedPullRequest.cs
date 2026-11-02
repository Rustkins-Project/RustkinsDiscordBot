namespace RustkinsDiscordBot.Application.PullRequests.Models;

public sealed record TrackedPullRequest(
    PullRequestKey Key,
    ulong? DiscordChannelId,
    ulong? DiscordMessageId,
    string State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastRemindedAt,
    int ReminderCount
);
