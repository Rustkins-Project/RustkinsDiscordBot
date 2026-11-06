using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.Application.PullRequests.Models;

public sealed record TrackedPullRequest(
    PullRequestKey Key,
    ulong? DiscordChannelId,
    ulong? DiscordMessageId,
    PullRequestState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastRemindedAt,
    int ReminderCount
);
