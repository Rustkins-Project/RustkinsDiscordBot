namespace RustkinsDiscordBot.Application.PullRequests;

public sealed record PullRequestKey(long RepositoryId, string Repository, int Number);
