namespace RustkinsDiscordBot.Application.PullRequests;

public sealed record PendingPullRequest(Guid DeliveryId, PullRequestKey Key);
