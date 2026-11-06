namespace RustkinsDiscordBot.Domain.PullRequests;

public enum PullRequestState
{
    Open,
    Draft,
    Closed,
    Merged,
}

public static class PullRequestStateValues
{
    public static string ToValue(this PullRequestState state) =>
        state switch
        {
            PullRequestState.Open => "open",
            PullRequestState.Draft => "draft",
            PullRequestState.Closed => "closed",
            PullRequestState.Merged => "merged",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };

    public static PullRequestState Parse(string value) =>
        value switch
        {
            "open" => PullRequestState.Open,
            "draft" => PullRequestState.Draft,
            "closed" => PullRequestState.Closed,
            "merged" => PullRequestState.Merged,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown pull request state."
            ),
        };
}
