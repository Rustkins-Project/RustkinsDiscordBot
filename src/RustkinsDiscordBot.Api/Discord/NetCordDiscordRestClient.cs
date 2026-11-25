using System.Runtime.CompilerServices;
using NetCord;
using NetCord.Rest;

namespace RustkinsDiscordBot.Api.Discord;

internal sealed class NetCordDiscordRestClient(RestClient client) : IDiscordRestClient
{
    public async IAsyncEnumerable<DiscordRestMessage> GetMessagesAsync(
        ulong channelId,
        int batchSize,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        var messages = client.GetMessagesAsync(
            channelId,
            new PaginationProperties<ulong>().WithBatchSize(batchSize)
        );
        await foreach (var message in messages.WithCancellation(cancellationToken))
            yield return new DiscordRestMessage(
                message.Id,
                message.Author.Id,
                message.Content,
                message.CreatedAt
            );
    }

    public async Task<ulong> GetCurrentUserIdAsync(CancellationToken cancellationToken) =>
        (await client.GetCurrentUserAsync(cancellationToken: cancellationToken)).Id;

    public async IAsyncEnumerable<DiscordForumPost> GetForumPostsAsync(
        ulong guildId,
        ulong forumId,
        DateTimeOffset notBefore,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        var active = await client.GetActiveGuildThreadsAsync(
            guildId,
            cancellationToken: cancellationToken
        );
        foreach (var thread in active.Where(thread => thread.ParentId == forumId))
            yield return new DiscordForumPost(thread.Id, thread.Id, forumId, thread.Name);

        var archived = client.GetPublicArchivedGuildThreadsAsync(forumId);
        await foreach (var thread in archived.WithCancellation(cancellationToken))
        {
            if (thread.Metadata.ArchiveTimestamp < notBefore)
                break;
            yield return new DiscordForumPost(thread.Id, thread.Id, forumId, thread.Name);
        }
    }

    public async Task<DiscordRestMessage> GetMessageAsync(
        ulong channelId,
        ulong messageId,
        CancellationToken cancellationToken
    )
    {
        var message = await client.GetMessageAsync(
            channelId,
            messageId,
            cancellationToken: cancellationToken
        );
        return new DiscordRestMessage(
            message.Id,
            message.Author.Id,
            message.Content,
            message.CreatedAt
        );
    }

    public async Task<ulong?> GetThreadParentIdAsync(
        ulong threadId,
        CancellationToken cancellationToken
    )
    {
        var channel = await client.GetChannelAsync(threadId, cancellationToken: cancellationToken);
        return channel is GuildThread thread ? thread.ParentId : null;
    }

    public async Task<DiscordForumPost> CreateForumPostAsync(
        ulong forumId,
        string name,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken,
        IReadOnlyList<EmbedProperties>? embeds = null
    )
    {
        var message = new ForumGuildThreadMessageProperties()
            .WithContent(content)
            .WithAllowedMentions(AllowedMentionsProperties.None.WithAllowedUsers(allowedUserIds));
        if (embeds is not null)
            message.WithEmbeds(embeds);
        var thread = await client.CreateForumGuildThreadAsync(
            forumId,
            new ForumGuildThreadProperties(name, message),
            cancellationToken: cancellationToken
        );
        return new DiscordForumPost(thread.Id, thread.Message.Id, forumId, thread.Name);
    }

    public async Task<ulong> SendMessageAsync(
        ulong channelId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken
    )
    {
        var sent = await client.SendMessageAsync(
            channelId,
            new MessageProperties()
                .WithContent(content)
                .WithAllowedMentions(
                    AllowedMentionsProperties.None.WithAllowedUsers(allowedUserIds)
                ),
            cancellationToken: cancellationToken
        );
        return sent.Id;
    }

    public async Task ModifyMessageAsync(
        ulong channelId,
        ulong messageId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken,
        IReadOnlyList<EmbedProperties>? embeds = null
    )
    {
        var channel = await client.GetChannelAsync(channelId, cancellationToken: cancellationToken);
        if (channel is GuildThread { Metadata.Archived: true })
            await client.ModifyGuildChannelAsync(
                channelId,
                options => options.WithArchived(false),
                cancellationToken: cancellationToken
            );

        await client.ModifyMessageAsync(
            channelId,
            messageId,
            message =>
            {
                message
                    .WithContent(content)
                    .WithAllowedMentions(
                        AllowedMentionsProperties.None.WithAllowedUsers(allowedUserIds)
                    );
                if (embeds is not null)
                    message.WithEmbeds(embeds);
            },
            cancellationToken: cancellationToken
        );
    }
}
