using RustkinsDiscordBot.Domain.PullRequests;

using RustkinsDiscordBot.Application.PullRequests.Models;

namespace RustkinsDiscordBot.Application.PullRequests.Contracts;

public interface IPullRequestSource
{
    Task<PullRequestSnapshot> GetAsync(PullRequestKey key, CancellationToken cancellationToken);
}
