namespace RustkinsDiscordBot.Application.PullRequests.Models;

public sealed record PendingPullRequest(Guid DeliveryId, PullRequestKey Key);
