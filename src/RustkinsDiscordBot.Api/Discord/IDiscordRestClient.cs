using NetCord.Rest;

namespace RustkinsDiscordBot.Api.Discord;

public interface IDiscordRestClient
{
    IAsyncEnumerable<DiscordRestMessage> GetMessagesAsync(
        ulong channelId,
        int batchSize,
        CancellationToken cancellationToken
    );

    Task<ulong> GetCurrentUserIdAsync(CancellationToken cancellationToken);

    IAsyncEnumerable<DiscordForumPost> GetForumPostsAsync(
        ulong guildId,
        ulong forumId,
        DateTimeOffset notBefore,
        CancellationToken cancellationToken
    );

    Task<DiscordRestMessage> GetMessageAsync(
        ulong channelId,
        ulong messageId,
        CancellationToken cancellationToken
    );

    Task<ulong?> GetThreadParentIdAsync(ulong threadId, CancellationToken cancellationToken);

    Task<DiscordForumPost> CreateForumPostAsync(
        ulong forumId,
        string name,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken,
        IReadOnlyList<EmbedProperties>? embeds = null
    );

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
        CancellationToken cancellationToken,
        IReadOnlyList<EmbedProperties>? embeds = null
    );
}

public sealed record DiscordRestMessage(
    ulong Id,
    ulong AuthorId,
    string Content,
    DateTimeOffset CreatedAt
);

public sealed record DiscordForumPost(ulong ThreadId, ulong MessageId, ulong ParentId, string Name);
