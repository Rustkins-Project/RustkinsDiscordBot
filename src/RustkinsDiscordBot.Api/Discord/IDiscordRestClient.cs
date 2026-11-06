namespace RustkinsDiscordBot.Api.Discord;

public interface IDiscordRestClient
{
    IAsyncEnumerable<DiscordRestMessage> GetMessagesAsync(
        ulong channelId,
        int batchSize,
        CancellationToken cancellationToken
    );

    Task<ulong> GetCurrentUserIdAsync(CancellationToken cancellationToken);

    Task<ulong> SendMessageAsync(
        ulong channelId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken
    );

    Task ModifyMessageAsync(
        ulong channelId,
        ulong messageId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken
    );

    Task<DiscordGuildThread> CreateGuildThreadAsync(
        ulong channelId,
        ulong messageId,
        string name,
        CancellationToken cancellationToken
    );

    Task<DiscordGuildThread?> GetGuildThreadAsync(
        ulong channelId,
        CancellationToken cancellationToken
    );
}

public sealed record DiscordRestMessage(
    ulong Id,
    ulong AuthorId,
    string Content,
    DateTimeOffset CreatedAt
);

public sealed record DiscordGuildThread(ulong Id, ulong? ParentId);
