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
        CancellationToken cancellationToken
    ) =>
        await client.ModifyMessageAsync(
            channelId,
            messageId,
            message =>
                message
                    .WithContent(content)
                    .WithAllowedMentions(
                        AllowedMentionsProperties.None.WithAllowedUsers(allowedUserIds)
                    ),
            cancellationToken: cancellationToken
        );

    public async Task<DiscordGuildThread> CreateGuildThreadAsync(
        ulong channelId,
        ulong messageId,
        string name,
        CancellationToken cancellationToken
    )
    {
        var thread = await client.CreateGuildThreadAsync(
            channelId,
            messageId,
            new GuildThreadFromMessageProperties(name),
            cancellationToken: cancellationToken
        );
        return new DiscordGuildThread(thread.Id, thread.ParentId);
    }

    public async Task<DiscordGuildThread?> GetGuildThreadAsync(
        ulong channelId,
        CancellationToken cancellationToken
    )
    {
        var channel = await client.GetChannelAsync(channelId, cancellationToken: cancellationToken);
        return channel is GuildThread thread
            ? new DiscordGuildThread(thread.Id, thread.ParentId)
            : null;
    }
}
