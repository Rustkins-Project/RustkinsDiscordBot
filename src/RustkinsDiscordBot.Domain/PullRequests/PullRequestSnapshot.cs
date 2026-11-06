namespace RustkinsDiscordBot.Domain.PullRequests;

public sealed record PullRequestSnapshot(
    long RepositoryId,
    string Repository,
    int Number,
    string Title,
    string Author,
    string? Description,
    string Url,
    string Head,
    string Base,
    string HeadSha,
    PullRequestState State,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> RequestedReviewers,
    IReadOnlyList<string> RequestedTeams,
    int CommentCount,
    int ReviewEventCount,
    IReadOnlyList<string> Approvers,
    IReadOnlyList<string> ChangesRequestedBy,
    string Checks
);
