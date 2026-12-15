using System.Runtime.CompilerServices;
using RustkinsDiscordBot.Api;
using RustkinsDiscordBot.Api.Discord;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordMessageReconcilerTests
{
    [Fact]
    public async Task ForumPost_IsMatchedByNameAndBotOwnedStarterMessage()
    {
        var client = new FakeDiscordRestClient();
        client.ForumPosts.AddRange([
            new DiscordForumPost(90, 90, 10, "Post marker"),
            new DiscordForumPost(91, 91, 10, "Post marker"),
        ]);
        client.Messages.AddRange([
            new DiscordRestMessage(90, 7, "content marker", DateTimeOffset.UtcNow),
            new DiscordRestMessage(
                91,
                client.CurrentUserId,
                "content marker",
                DateTimeOffset.UtcNow
            ),
        ]);
        var reconciler = new DiscordMessageReconciler(client);

        var found = await reconciler.FindForumPostAsync(
            1,
            10,
            "marker",
            DateTimeOffset.UtcNow,
            default
        );

        Assert.Equal((ulong)91, found?.ThreadId);
    }

    [Fact]
    public async Task DiscordBoundary_UsesBoundedPageSizeAndCachesBotIdentity()
    {
        var now = DateTimeOffset.UtcNow;
        var client = new FakeDiscordRestClient();
        client.Messages.AddRange([
            new DiscordRestMessage(1, 7, "marker", now),
            new DiscordRestMessage(2, client.CurrentUserId, "marker", now),
        ]);
        var reconciler = new DiscordMessageReconciler(client);

        var first = await reconciler.FindAsync(10, "marker", now, default);
        var second = await reconciler.FindAsync(10, "marker", now, default);

        Assert.Equal((ulong)2, first?.Id);
        Assert.Equal((ulong)2, second?.Id);
        Assert.Equal(1, client.CurrentUserCalls);
        Assert.Equal(DiscordMessageReconciler.PageSize, client.RequestedBatchSize);
    }

    [Fact]
    public async Task MarkerAfterMoreThanOnePage_IsFoundWithinBound()
    {
        var now = DateTimeOffset.UtcNow;
        var messages = Enumerable
            .Range(0, 250)
            .Select(index => new Message(
                42,
                index == 149 ? "marker" : "other",
                now.AddMinutes(-index)
            ));

        var found = await FindAsync(Stream(messages), now.AddDays(-1), default);

        Assert.NotNull(found);
        Assert.Equal("marker", found.Content);
    }

    [Fact]
    public async Task MarkerBeyondMaximumPages_IsNotRead()
    {
        var now = DateTimeOffset.UtcNow;
        var read = 0;
        var messages = Enumerable
            .Range(0, DiscordMessageReconciler.PageSize * DiscordMessageReconciler.MaxPages + 10)
            .Select(index => new Message(
                42,
                index == 505 ? "marker" : "other",
                now.AddMinutes(-index)
            ));

        var found = await FindAsync(
            CountingStream(messages, () => read++),
            now.AddYears(-1),
            default
        );

        Assert.Null(found);
        Assert.InRange(
            read,
            DiscordMessageReconciler.PageSize * DiscordMessageReconciler.MaxPages,
            DiscordMessageReconciler.PageSize * DiscordMessageReconciler.MaxPages + 1
        );
    }

    [Fact]
    public async Task MessagesOlderThanOperationWindow_AreNotReadFurther()
    {
        var now = DateTimeOffset.UtcNow;
        var read = 0;
        var messages = Enumerable
            .Range(0, 200)
            .Select(index => new Message(
                42,
                index == 150 ? "marker" : "other",
                now.AddMinutes(-index)
            ));

        var found = await FindAsync(
            CountingStream(messages, () => read++),
            now.AddMinutes(-20),
            default
        );

        Assert.Null(found);
        Assert.InRange(read, 21, 22);
    }

    [Fact]
    public async Task Cancellation_StopsEnumeration()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            FindAsync(
                Stream([new Message(42, "marker", DateTimeOffset.UtcNow)]),
                DateTimeOffset.MinValue,
                cancellation.Token
            )
        );
    }

    private static Task<Message?> FindAsync(
        IAsyncEnumerable<Message> messages,
        DateTimeOffset notBefore,
        CancellationToken cancellationToken
    ) =>
        DiscordMessageReconciler.FindAsync(
            messages,
            message => message.AuthorId,
            message => message.Content,
            message => message.CreatedAt,
            42,
            "marker",
            notBefore,
            cancellationToken
        );

    private static async IAsyncEnumerable<Message> Stream(
        IEnumerable<Message> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        foreach (var message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return message;
            await Task.Yield();
        }
    }

    private static async IAsyncEnumerable<Message> CountingStream(
        IEnumerable<Message> messages,
        Action read,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        await foreach (var message in Stream(messages, cancellationToken))
        {
            read();
            yield return message;
        }
    }

    private sealed record Message(ulong AuthorId, string Content, DateTimeOffset CreatedAt);
}
