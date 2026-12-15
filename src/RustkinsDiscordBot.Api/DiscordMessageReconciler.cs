using RustkinsDiscordBot.Api.Discord;

namespace RustkinsDiscordBot.Api;

public sealed class DiscordMessageReconciler(IDiscordRestClient client)
{
    internal const int PageSize = 100;
    internal const int MaxPages = 5;
    internal static readonly TimeSpan CreationGrace = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _botLock = new(1, 1);
    private ulong? _botId;

    public async Task<DiscordRestMessage?> FindAsync(
        ulong channelId,
        string marker,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken
    )
    {
        var botId = await GetBotIdAsync(cancellationToken);
        var messages = client.GetMessagesAsync(channelId, PageSize, cancellationToken);
        return await FindAsync(
            messages,
            message => message.AuthorId,
            message => message.Content,
            message => message.CreatedAt,
            botId,
            marker,
            createdAt - CreationGrace,
            cancellationToken
        );
    }

    public async Task<DiscordForumPost?> FindForumPostAsync(
        ulong guildId,
        ulong forumId,
        string marker,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken
    )
    {
        var botId = await GetBotIdAsync(cancellationToken);
        var notBefore =
            createdAt <= DateTimeOffset.MinValue + CreationGrace
                ? DateTimeOffset.MinValue
                : createdAt - CreationGrace;
        var posts = client.GetForumPostsAsync(guildId, forumId, notBefore, cancellationToken);
        await foreach (var post in posts.WithCancellation(cancellationToken))
        {
            if (!post.Name.EndsWith(marker, StringComparison.Ordinal))
                continue;
            DiscordRestMessage message;
            try
            {
                message = await client.GetMessageAsync(
                    post.ThreadId,
                    post.MessageId,
                    cancellationToken
                );
            }
            catch (NetCord.Rest.RestException exception)
                when (DiscordReferenceRepair.IsMissing(exception))
            {
                continue;
            }
            if (
                message.AuthorId == botId
                && message.Content.EndsWith(marker, StringComparison.Ordinal)
            )
                return post;
        }
        return null;
    }

    internal static async Task<T?> FindAsync<T>(
        IAsyncEnumerable<T> messages,
        Func<T, ulong> authorId,
        Func<T, string> content,
        Func<T, DateTimeOffset> createdAt,
        ulong botId,
        string marker,
        DateTimeOffset notBefore,
        CancellationToken cancellationToken
    )
        where T : class
    {
        var inspected = 0;
        await foreach (var message in messages.WithCancellation(cancellationToken))
        {
            if (inspected++ >= PageSize * MaxPages || createdAt(message) < notBefore)
                break;
            if (
                authorId(message) == botId
                && content(message).EndsWith(marker, StringComparison.Ordinal)
            )
                return message;
        }
        return null;
    }

    private async Task<ulong> GetBotIdAsync(CancellationToken cancellationToken)
    {
        if (_botId is ulong cached)
            return cached;
        await _botLock.WaitAsync(cancellationToken);
        try
        {
            if (_botId is null)
                _botId = await client.GetCurrentUserIdAsync(cancellationToken);
            return _botId.Value;
        }
        finally
        {
            _botLock.Release();
        }
    }
}
