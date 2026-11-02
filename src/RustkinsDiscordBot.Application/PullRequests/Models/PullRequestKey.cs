namespace RustkinsDiscordBot.Application.PullRequests.Models;

public sealed record PullRequestKey(long RepositoryId, string Repository, int Number);
