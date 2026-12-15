using System.Runtime.CompilerServices;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Discord;

namespace RustkinsDiscordBot.UnitTests;

internal sealed class FakeDiscordRestClient : IDiscordRestClient
{
    public ulong CurrentUserId { get; set; } = 42;
    public int CurrentUserCalls { get; private set; }
    public int RequestedBatchSize { get; private set; }
    public List<DiscordRestMessage> Messages { get; } = [];
    public List<DiscordForumPost> ForumPosts { get; } = [];
    public Dictionary<ulong, ulong?> ThreadParents { get; } = [];
    public List<DiscordForumPostCall> PostCreations { get; } = [];
    public List<DiscordSendCall> Sends { get; } = [];
    public List<DiscordModifyCall> Modifications { get; } = [];
    public Queue<ulong> SentMessageIds { get; } = [];
    public Queue<Exception> SendFailures { get; } = [];
    public Queue<Exception> ModifyFailures { get; } = [];
    public Exception? CurrentUserFailure { get; set; }
    public Exception? MessageEnumerationFailure { get; set; }
    public DiscordForumPost CreatedPost { get; set; } = new(300, 300, 20, "post");

    public async IAsyncEnumerable<DiscordRestMessage> GetMessagesAsync(
        ulong channelId,
        int batchSize,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        RequestedBatchSize = batchSize;
        if (MessageEnumerationFailure is not null)
            throw MessageEnumerationFailure;
        foreach (var message in Messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return message;
            await Task.Yield();
        }
    }

    public Task<ulong> GetCurrentUserIdAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CurrentUserCalls++;
        return CurrentUserFailure is null
            ? Task.FromResult(CurrentUserId)
            : Task.FromException<ulong>(CurrentUserFailure);
    }

    public async IAsyncEnumerable<DiscordForumPost> GetForumPostsAsync(
        ulong guildId,
        ulong forumId,
        DateTimeOffset notBefore,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        foreach (var post in ForumPosts.Where(post => post.ParentId == forumId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return post;
            await Task.Yield();
        }
    }

    public Task<DiscordRestMessage> GetMessageAsync(
        ulong channelId,
        ulong messageId,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Messages.Single(message => message.Id == messageId));
    }

    public Task<ulong?> GetThreadParentIdAsync(ulong threadId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ThreadParents.TryGetValue(threadId, out var parent) ? parent : null);
    }

    public Task<DiscordForumPost> CreateForumPostAsync(
        ulong forumId,
        string name,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken,
        IReadOnlyList<EmbedProperties>? embeds = null
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        PostCreations.Add(
            new DiscordForumPostCall(forumId, name, content, [.. allowedUserIds], embeds)
        );
        if (SendFailures.TryDequeue(out var failure))
            return Task.FromException<DiscordForumPost>(failure);
        var offset = (ulong)(PostCreations.Count - 1);
        var post = CreatedPost with
        {
            ThreadId = CreatedPost.ThreadId + offset,
            MessageId = CreatedPost.MessageId + offset,
            ParentId = forumId,
            Name = name,
        };
        ForumPosts.Add(post);
        Messages.Add(
            new DiscordRestMessage(post.MessageId, CurrentUserId, content, DateTimeOffset.UtcNow)
        );
        return Task.FromResult(post);
    }

    public Task<ulong> SendMessageAsync(
        ulong channelId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        Sends.Add(new DiscordSendCall(channelId, content, [.. allowedUserIds]));
        if (SendFailures.TryDequeue(out var failure))
            return Task.FromException<ulong>(failure);
        return Task.FromResult(SentMessageIds.TryDequeue(out var id) ? id : 100UL);
    }

    public Task ModifyMessageAsync(
        ulong channelId,
        ulong messageId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken,
        IReadOnlyList<EmbedProperties>? embeds = null
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        Modifications.Add(
            new DiscordModifyCall(channelId, messageId, content, [.. allowedUserIds], embeds)
        );
        return ModifyFailures.TryDequeue(out var failure)
            ? Task.FromException(failure)
            : Task.CompletedTask;
    }
}

internal sealed record DiscordSendCall(
    ulong ChannelId,
    string Content,
    IReadOnlyList<ulong> AllowedUserIds
);

internal sealed record DiscordModifyCall(
    ulong ChannelId,
    ulong MessageId,
    string Content,
    IReadOnlyList<ulong> AllowedUserIds,
    IReadOnlyList<EmbedProperties>? Embeds
);

internal sealed record DiscordForumPostCall(
    ulong ForumId,
    string Name,
    string Content,
    IReadOnlyList<ulong> AllowedUserIds,
    IReadOnlyList<EmbedProperties>? Embeds
);
