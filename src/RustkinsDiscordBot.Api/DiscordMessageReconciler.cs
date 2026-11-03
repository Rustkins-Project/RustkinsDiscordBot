using NetCord.Rest;

namespace RustkinsDiscordBot.Api;

public sealed class DiscordMessageReconciler(RestClient client)
{
    internal const int PageSize = 100;
    internal const int MaxPages = 5;
    internal static readonly TimeSpan CreationGrace = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _botLock = new(1, 1);
    private ulong? _botId;

    public async Task<RestMessage?> FindAsync(
        ulong channelId,
        string marker,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken
    )
    {
        var botId = await GetBotIdAsync(cancellationToken);
        var messages = client.GetMessagesAsync(
            channelId,
            new PaginationProperties<ulong>().WithBatchSize(PageSize)
        );
        return await FindAsync(
            messages,
            message => message.Author.Id,
            message => message.Content,
            message => message.CreatedAt,
            botId,
            marker,
            createdAt - CreationGrace,
            cancellationToken
        );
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
                _botId = (
                    await client.GetCurrentUserAsync(cancellationToken: cancellationToken)
                ).Id;
            return _botId.Value;
        }
        finally
        {
            _botLock.Release();
        }
    }
}
