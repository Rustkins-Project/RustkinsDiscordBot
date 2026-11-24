using System.Net;
using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Api.PullRequests;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordPullRequestMessagesTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task NewPullRequest_CreatesForumPostWithOnlyRequestedMentions()
    {
        var client = new FakeDiscordRestClient { CreatedPost = new(91, 92, 10, "post") };
        var messages = CreateMessages(client);

        var reference = await messages.UpsertAsync(Snapshot(), null, "content", [7, 8], default);

        Assert.Equal(new DiscordMessageReference(91, 92), reference);
        var post = Assert.Single(client.PostCreations);
        Assert.Equal((ulong)10, post.ForumId);
        Assert.Equal("content", post.Content);
        Assert.Equal([7UL, 8UL], post.AllowedUserIds);
    }

    [Fact]
    public async Task ExistingReference_ModifiesMessageWithoutScanningHistory()
    {
        var client = new FakeDiscordRestClient();
        client.ThreadParents[11] = 10;
        var messages = CreateMessages(client);

        var reference = await messages.UpsertAsync(
            Snapshot(),
            new DiscordMessageReference(11, 92),
            "updated",
            [7],
            default
        );

        Assert.Equal(new DiscordMessageReference(11, 92), reference);
        Assert.Equal(0, client.CurrentUserCalls);
        var modified = Assert.Single(client.Modifications);
        Assert.Equal(
            (11UL, 92UL, "updated"),
            (modified.ChannelId, modified.MessageId, modified.Content)
        );
    }

    [Fact]
    public async Task ReferenceInOldChannel_IsRecreatedInConfiguredForum()
    {
        var client = new FakeDiscordRestClient();
        client.ThreadParents[11] = null;
        var messages = CreateMessages(client);

        var reference = await messages.UpsertAsync(
            Snapshot(),
            new DiscordMessageReference(11, 92),
            "updated " + PullRequestMessageMarker.ForPullRequest(42, 7),
            [],
            default
        );

        Assert.Equal(new DiscordMessageReference(300, 300), reference);
        Assert.Single(client.PostCreations);
        Assert.Empty(client.Modifications);
    }

    [Fact]
    public async Task DeletedReference_UsesExistingReconciledMessage()
    {
        var client = new FakeDiscordRestClient();
        client.ThreadParents[11] = 10;
        client.ModifyFailures.Enqueue(MissingMessage());
        client.ForumPosts.Add(
            new DiscordForumPost(93, 93, 10, "PR " + PullRequestMessageMarker.ForPullRequest(42, 7))
        );
        client.Messages.Add(
            new DiscordRestMessage(
                93,
                client.CurrentUserId,
                "content " + PullRequestMessageMarker.ForPullRequest(42, 7),
                CreatedAt
            )
        );
        var messages = CreateMessages(client);

        var reference = await messages.UpsertAsync(
            Snapshot(),
            new DiscordMessageReference(11, 92),
            "updated",
            [],
            default
        );

        Assert.Equal(new DiscordMessageReference(93, 93), reference);
        Assert.Equal(2, client.Modifications.Count);
        Assert.Empty(client.PostCreations);
    }

    [Fact]
    public async Task ForbiddenReference_IsNotTreatedAsDeleted()
    {
        var forbidden = new RestException(
            HttpStatusCode.Forbidden,
            "Forbidden",
            new RestError(50013, "Missing Permissions", null)
        );
        var client = new FakeDiscordRestClient();
        client.ThreadParents[11] = 10;
        client.ModifyFailures.Enqueue(forbidden);
        var messages = CreateMessages(client);

        var thrown = await Assert.ThrowsAsync<RestException>(() =>
            messages.UpsertAsync(
                Snapshot(),
                new DiscordMessageReference(11, 92),
                "updated",
                [],
                default
            )
        );

        Assert.Same(forbidden, thrown);
        Assert.Empty(client.PostCreations);
        Assert.Equal(0, client.CurrentUserCalls);
    }

    [Fact]
    public async Task RateLimitAndCancellation_ArePropagated()
    {
        var rateLimit = new RestException(
            HttpStatusCode.TooManyRequests,
            "Too Many Requests",
            new RestError(0, "Rate limited", null)
        );
        var client = new FakeDiscordRestClient();
        client.SendFailures.Enqueue(rateLimit);
        var messages = CreateMessages(client);

        var thrown = await Assert.ThrowsAsync<RestException>(() =>
            messages.UpsertAsync(Snapshot(), null, "content", [], default)
        );
        Assert.Same(rateLimit, thrown);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            messages.UpsertAsync(Snapshot(), null, "content", [], cancellation.Token)
        );
    }

    [Fact]
    public async Task ExistingReminderMarker_PreventsDuplicateSend()
    {
        var snapshot = Snapshot();
        var client = new FakeDiscordRestClient();
        client.ForumPosts.Add(
            new DiscordForumPost(
                94,
                94,
                10,
                "Rappel " + PullRequestMessageMarker.ForReminder(42, 7, 2)
            )
        );
        client.Messages.Add(
            new DiscordRestMessage(
                94,
                client.CurrentUserId,
                "reminder " + PullRequestMessageMarker.ForReminder(42, 7, 2),
                DateTimeOffset.UtcNow
            )
        );
        var messages = CreateMessages(client);

        await messages.RemindAsync(snapshot, 2, [7], default);

        Assert.Empty(client.PostCreations);
    }

    private static DiscordPullRequestMessages CreateMessages(FakeDiscordRestClient client) =>
        new(
            client,
            new DiscordMessageReconciler(client),
            Options.Create(
                new DiscordOptions
                {
                    GuildId = 1,
                    Channels = new DiscordChannelOptions { PullRequests = 10 },
                }
            ),
            TimeProvider.System
        );

    private static PullRequestSnapshot Snapshot() =>
        new(
            42,
            "Rustkins/bot",
            7,
            "Title",
            "alice",
            null,
            "https://github.com/Rustkins/bot/pull/7",
            "feature",
            "main",
            "abcdef123",
            PullRequestState.Open,
            CreatedAt,
            [],
            [],
            0,
            0,
            [],
            [],
            "success"
        );

    private static RestException MissingMessage() =>
        new(HttpStatusCode.NotFound, "Not Found", new RestError(10008, "Unknown Message", null));
}
