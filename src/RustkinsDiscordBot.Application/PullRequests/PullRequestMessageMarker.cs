namespace RustkinsDiscordBot.Application.PullRequests;

public static class PullRequestMessageMarker
{
    public static string ForPullRequest(long repositoryId, int number) =>
        $"[rustkins-pr:{repositoryId}:{number}]";

    public static string ForReminder(long repositoryId, int number, int ordinal) =>
        $"[rustkins-pr-reminder:{repositoryId}:{number}:{ordinal}]";

    public static bool IsTrailing(string content, string marker) =>
        content.EndsWith(marker, StringComparison.Ordinal);
}
