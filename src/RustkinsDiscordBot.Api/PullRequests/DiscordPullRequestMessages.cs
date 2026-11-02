using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Domain.PullRequests;

using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;

namespace RustkinsDiscordBot.Api.PullRequests;

public sealed class DiscordPullRequestMessages(RestClient client, IOptions<DiscordOptions> options)
    : IPullRequestMessages
{
    public async Task<DiscordMessageReference> UpsertAsync(
        PullRequestSnapshot snapshot,
        DiscordMessageReference? currentMessage,
        string content,
        IReadOnlyList<ulong> mentions,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.PullRequests;
        var allowed = AllowedMentionsProperties.None.WithAllowedUsers(mentions);
        if (currentMessage is { } existing)
        {
            await client.ModifyMessageAsync(
                existing.ChannelId,
                existing.MessageId,
                message => message.WithContent(content).WithAllowedMentions(allowed),
                cancellationToken: cancellationToken
            );
            return existing;
        }
        var marker = PullRequestMessageMarker.ForPullRequest(
            snapshot.RepositoryId,
            snapshot.Number
        );
        var bot = await client.GetCurrentUserAsync(cancellationToken: cancellationToken);
        await foreach (var message in client.GetMessagesAsync(channelId))
            if (
                message.Author.Id == bot.Id
                && PullRequestMessageMarker.IsTrailing(message.Content, marker)
            )
            {
                await client.ModifyMessageAsync(
                    channelId,
                    message.Id,
                    value => value.WithContent(content).WithAllowedMentions(allowed),
                    cancellationToken: cancellationToken
                );
                return new DiscordMessageReference(channelId, message.Id);
            }
        var sent = await client.SendMessageAsync(
            channelId,
            new MessageProperties().WithContent(content).WithAllowedMentions(allowed),
            cancellationToken: cancellationToken
        );
        return new DiscordMessageReference(channelId, sent.Id);
    }

    public async Task RemindAsync(
        PullRequestSnapshot snapshot,
        int ordinal,
        IReadOnlyList<ulong> mentions,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.PullRequests;
        var marker = PullRequestMessageMarker.ForReminder(
            snapshot.RepositoryId,
            snapshot.Number,
            ordinal
        );
        var bot = await client.GetCurrentUserAsync(cancellationToken: cancellationToken);
        await foreach (var message in client.GetMessagesAsync(channelId))
            if (
                message.Author.Id == bot.Id
                && PullRequestMessageMarker.IsTrailing(message.Content, marker)
            )
                return;
        var content =
            $"Rappel review : {snapshot.Repository} #{snapshot.Number} {snapshot.Url} {string.Join(" ", mentions.Select(id => $"<@{id}>"))} {marker}";
        await client.SendMessageAsync(
            channelId,
            new MessageProperties()
                .WithContent(content)
                .WithAllowedMentions(AllowedMentionsProperties.None.WithAllowedUsers(mentions)),
            cancellationToken: cancellationToken
        );
    }
}
