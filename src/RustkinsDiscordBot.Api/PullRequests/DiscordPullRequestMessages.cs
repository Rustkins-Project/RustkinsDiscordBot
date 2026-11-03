using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.Discord;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.Api.PullRequests;

public sealed class DiscordPullRequestMessages(
    RestClient client,
    DiscordMessageReconciler reconciler,
    IOptions<DiscordOptions> options,
    TimeProvider timeProvider
) : IPullRequestMessages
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
            return await DiscordReferenceRepair.RecoverAsync(
                async () =>
                {
                    await client.ModifyMessageAsync(
                        existing.ChannelId,
                        existing.MessageId,
                        message => message.WithContent(content).WithAllowedMentions(allowed),
                        cancellationToken: cancellationToken
                    );
                    return existing;
                },
                () =>
                    CreateOrReconcileAsync(snapshot, channelId, content, allowed, cancellationToken)
            );

        return await CreateOrReconcileAsync(
            snapshot,
            channelId,
            content,
            allowed,
            cancellationToken
        );
    }

    private async Task<DiscordMessageReference> CreateOrReconcileAsync(
        PullRequestSnapshot snapshot,
        ulong channelId,
        string content,
        AllowedMentionsProperties allowed,
        CancellationToken cancellationToken
    )
    {
        var marker = PullRequestMessageMarker.ForPullRequest(
            snapshot.RepositoryId,
            snapshot.Number
        );
        var message = await reconciler.FindAsync(
            channelId,
            marker,
            snapshot.CreatedAt,
            cancellationToken
        );
        if (message is not null)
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
        if (
            await reconciler.FindAsync(
                channelId,
                marker,
                timeProvider.GetUtcNow().AddDays(-7),
                cancellationToken
            )
            is not null
        )
            return;
        var teams =
            snapshot.RequestedTeams.Count == 0
                ? string.Empty
                : $"Équipes : {string.Join(", ", snapshot.RequestedTeams.Select(team => DiscordText.Sanitize(team, 100)))}";
        var content =
            $"Rappel review : {snapshot.Repository} #{snapshot.Number} {snapshot.Url} {string.Join(" ", mentions.Select(id => $"<@{id}>"))} {teams} {marker}";
        await client.SendMessageAsync(
            channelId,
            new MessageProperties()
                .WithContent(content)
                .WithAllowedMentions(AllowedMentionsProperties.None.WithAllowedUsers(mentions)),
            cancellationToken: cancellationToken
        );
    }
}
