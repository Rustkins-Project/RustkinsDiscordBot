using RustkinsDiscordBot.Domain.PullRequests;

using RustkinsDiscordBot.Application.PullRequests.Models;

namespace RustkinsDiscordBot.Application.PullRequests.Contracts;

public interface IPullRequestMessages
{
    Task<DiscordMessageReference> UpsertAsync(
        PullRequestSnapshot snapshot,
        DiscordMessageReference? message,
        string content,
        IReadOnlyList<ulong> mentions,
        CancellationToken cancellationToken
    );

    Task RemindAsync(
        PullRequestSnapshot snapshot,
        int ordinal,
        IReadOnlyList<ulong> mentions,
        CancellationToken cancellationToken
    );
}
