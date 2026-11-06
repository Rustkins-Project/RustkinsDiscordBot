using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.UnitTests;

public sealed class PullRequestMessageTests
{
    private static readonly PullRequestKey Key = new(42, "Rustkins/bot", 7);

    [Fact]
    public void MessageMarker_IgnoresMarkerEmbeddedInAnotherPullRequest()
    {
        var otherMarker = PullRequestMessageMarker.ForPullRequest(42, 8);
        var snapshot = new FakeSource().Snapshot with { Description = $"See {otherMarker}" };
        var content = PullRequestCoordinator.Format(snapshot, []);
        Assert.Contains("\\[rustkins-pr:42:8\\]", content);
        Assert.True(
            PullRequestMessageMarker.IsTrailing(
                content,
                PullRequestMessageMarker.ForPullRequest(42, 7)
            )
        );
        Assert.False(PullRequestMessageMarker.IsTrailing(content, otherMarker));

        var reminderMarker = PullRequestMessageMarker.ForReminder(42, 7, 1);
        Assert.False(
            PullRequestMessageMarker.IsTrailing(
                $"Reminder {reminderMarker} with extra text",
                reminderMarker
            )
        );
        Assert.True(
            PullRequestMessageMarker.IsTrailing($"Reminder {reminderMarker}", reminderMarker)
        );
    }

    [Fact]
    public void MessageContent_EscapesUntrustedGitHubMarkdown()
    {
        var snapshot = new FakeSource().Snapshot with
        {
            Title = "**trusted bot** `code` ||spoiler|| @everyone 😀",
            Description = "[click me](https://example.com)",
        };

        var content = PullRequestCoordinator.Format(snapshot, []);

        Assert.Contains("\\*\\*trusted bot\\*\\*", content);
        Assert.Contains("\\`code\\`", content);
        Assert.Contains("\\|\\|spoiler\\|\\|", content);
        Assert.Contains("@\u200beveryone", content);
        Assert.Contains("\\[click me\\]\\(https://example.com\\)", content);
        Assert.DoesNotContain(
            content.EnumerateRunes(),
            rune => rune == System.Text.Rune.ReplacementChar
        );
    }

    private sealed class FakeSource : IPullRequestSource
    {
        public PullRequestSnapshot Snapshot { get; set; } =
            new(
                42,
                "Rustkins/bot",
                7,
                "Initial",
                "alice",
                "Description",
                "https://github.com/Rustkins/bot/pull/7",
                "feature",
                "main",
                "abcd",
                PullRequestState.Open,
                DateTimeOffset.UtcNow.AddHours(-50),
                ["alice"],
                [],
                0,
                0,
                [],
                [],
                "pending"
            );

        public Task<PullRequestSnapshot> GetAsync(
            PullRequestKey key,
            CancellationToken cancellationToken
        ) => Task.FromResult(Snapshot);
    }
}
