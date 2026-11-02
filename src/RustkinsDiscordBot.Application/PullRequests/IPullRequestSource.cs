using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.Application.PullRequests;

public interface IPullRequestSource
{
    Task<PullRequestSnapshot> GetAsync(PullRequestKey key, CancellationToken cancellationToken);
}
