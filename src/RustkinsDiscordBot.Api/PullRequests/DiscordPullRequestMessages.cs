using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Application.Discord;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.Api.PullRequests;

public sealed class DiscordPullRequestMessages(
    IDiscordRestClient client,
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
        if (currentMessage is { } existing)
            return await DiscordReferenceRepair.RecoverAsync(
                async () =>
                {
                    await client.ModifyMessageAsync(
                        existing.ChannelId,
                        existing.MessageId,
                        content,
                        mentions,
                        cancellationToken
                    );
                    return existing;
                },
                () =>
                    CreateOrReconcileAsync(
                        snapshot,
                        channelId,
                        content,
                        mentions,
                        cancellationToken
                    )
            );

        return await CreateOrReconcileAsync(
            snapshot,
            channelId,
            content,
            mentions,
            cancellationToken
        );
    }

    private async Task<DiscordMessageReference> CreateOrReconcileAsync(
        PullRequestSnapshot snapshot,
        ulong channelId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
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
                content,
                allowedUserIds,
                cancellationToken
            );
            return new DiscordMessageReference(channelId, message.Id);
        }
        var messageId = await client.SendMessageAsync(
            channelId,
            content,
            allowedUserIds,
            cancellationToken
        );
        return new DiscordMessageReference(channelId, messageId);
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
        await client.SendMessageAsync(channelId, content, mentions, cancellationToken);
    }
}
