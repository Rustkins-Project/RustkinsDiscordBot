using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api;
using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.ContinuousIntegration;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordForumPublicationTests
{
    [Fact]
    public async Task WorkflowNotification_CreatesForumPostOnlyOnce()
    {
        var client = new FakeDiscordRestClient();
        var messages = new DiscordWorkflowMessages(
            client,
            new DiscordMessageReconciler(client),
            Options()
        );
        var notification = new WorkflowNotification(
            Guid.NewGuid(),
            new WorkflowRun(
                42,
                "Rustkins/bot",
                9,
                "CI",
                "branch:main",
                "main",
                101,
                1,
                1,
                WorkflowConclusion.Failure,
                "abcdef123456",
                "https://github.com/Rustkins/bot/actions/runs/101"
            ),
            WorkflowNotificationKind.Failure,
            []
        );

        await messages.SendAsync(notification, default);
        await messages.SendAsync(notification, default);

        var post = Assert.Single(client.PostCreations);
        Assert.Equal((ulong)40, post.ForumId);
        Assert.EndsWith($"[rustkins-ci:{notification.Id:N}]", post.Name);
    }

    [Fact]
    public async Task ActivityPages_CreatePostsAndUpdateStarterMessages()
    {
        var client = new FakeDiscordRestClient();
        var reconciler = new DiscordMessageReconciler(client);
        var options = Options();
        var date = new DateOnly(2026, 11, 4);
        var now = new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);
        var digest = new ActivityDigest(date, now.AddDays(-1), now.AddDays(-1), []);
        var summary = new ActivityDailySummary(
            date,
            "Bilan",
            [new ActivityMemberSummary("Timothy", "Fini", "En cours", "", "")]
        );
        var digestMessages = new DiscordActivityDigestMessages(client, reconciler, options);
        var summaryMessages = new DiscordActivitySummaryMessages(client, reconciler, options);

        await digestMessages.SendAsync(digest, default);
        await summaryMessages.SendAsync(digest, summary, default);
        await digestMessages.SendAsync(digest, default);
        await summaryMessages.SendAsync(digest, summary, default);

        Assert.Equal(2, client.PostCreations.Count);
        Assert.All(client.PostCreations, post => Assert.Equal((ulong)50, post.ForumId));
        Assert.Single(client.PostCreations[1].Embeds!);
        Assert.Equal(2, client.Modifications.Count);
        Assert.Single(client.Modifications[1].Embeds!);
    }

    private static IOptions<DiscordOptions> Options() =>
        Microsoft.Extensions.Options.Options.Create(
            new DiscordOptions
            {
                GuildId = 1,
                Channels = new DiscordChannelOptions { CiAlerts = 40, Activities = 50 },
            }
        );
}
