using System.Text;
using RustkinsDiscordBot.Application.Discord;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.Application.PullRequests;

public sealed class PullRequestCoordinator(
    IPullRequestSource source,
    IPullRequestMessages messages,
    IPullRequestStore store,
    TeamDirectory team
)
{
    public async Task SynchronizeAsync(PullRequestKey key, CancellationToken cancellationToken)
    {
        var snapshot = await source.GetAsync(key, cancellationToken);
        var tracked = await store.FindAsync(key, cancellationToken);
        var mentions = MentionedReviewers(snapshot, team);
        var message = await messages.UpsertAsync(
            snapshot,
            tracked is { DiscordChannelId: ulong channelId, DiscordMessageId: ulong messageId }
                ? new DiscordMessageReference(channelId, messageId)
                : null,
            Format(snapshot, mentions),
            mentions,
            cancellationToken
        );
        await store.SaveAsync(
            new TrackedPullRequest(
                key,
                message.ChannelId,
                message.MessageId,
                snapshot.State,
                snapshot.CreatedAt,
                tracked?.LastRemindedAt,
                tracked?.ReminderCount ?? 0
            ),
            cancellationToken
        );
    }

    public async Task RemindAsync(
        TrackedPullRequest tracked,
        DateTimeOffset now,
        TimeSpan delay,
        TimeSpan interval,
        int maximum,
        CancellationToken cancellationToken
    )
    {
        if (tracked.ReminderCount >= maximum || tracked.State != PullRequestState.Open)
            return;
        if (
            now
            < (tracked.LastRemindedAt ?? tracked.CreatedAt)
                + (tracked.LastRemindedAt is null ? delay : interval)
        )
            return;

        var snapshot = await source.GetAsync(tracked.Key, cancellationToken);
        if (snapshot.State != PullRequestState.Open || !HasRequestedReviews(snapshot))
        {
            await SynchronizeAsync(tracked.Key, cancellationToken);
            return;
        }

        var ordinal = tracked.ReminderCount + 1;
        await store.ReserveReminderAsync(tracked.Key, ordinal, now, cancellationToken);
    }

    public async Task SendReminderAsync(
        PendingReminder reminder,
        CancellationToken cancellationToken
    )
    {
        var snapshot = await source.GetAsync(reminder.Key, cancellationToken);
        if (snapshot.State == PullRequestState.Open && HasRequestedReviews(snapshot))
            await messages.RemindAsync(
                snapshot,
                reminder.Ordinal,
                MentionedReviewers(snapshot, team),
                cancellationToken
            );
        await store.CompleteReminderAsync(reminder, cancellationToken);
    }

    private static ulong[] MentionedReviewers(PullRequestSnapshot snapshot, TeamDirectory team) =>
        snapshot
            .RequestedReviewers.Select(team.FindDiscordId)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();

    private static bool HasRequestedReviews(PullRequestSnapshot snapshot) =>
        snapshot.RequestedReviewers.Count > 0 || snapshot.RequestedTeams.Count > 0;

    public static string Format(PullRequestSnapshot pr, IReadOnlyList<ulong> mentions)
    {
        var body = pr.Description is null ? null : DiscordText.Sanitize(pr.Description, 401);
        var title = DiscordText.Sanitize(pr.Title, 200);
        var builder = new StringBuilder();
        builder.AppendLine(
            $"**{DiscordText.Sanitize(pr.Repository, 150)} #{pr.Number} — {title}**"
        );
        builder.AppendLine($"{pr.Url}");
        builder.AppendLine(
            $"Auteur : {DiscordText.Sanitize(pr.Author, 100)} · {DiscordText.Sanitize(pr.Head, 150)} → {DiscordText.Sanitize(pr.Base, 150)} · {pr.State.ToValue()}"
        );
        if (!string.IsNullOrWhiteSpace(body))
            builder.AppendLine(body);
        builder.AppendLine(
            $"Reviewers demandés : {(pr.RequestedReviewers.Count == 0 ? "aucun" : string.Join(", ", pr.RequestedReviewers.Select(value => DiscordText.Sanitize(value, 100))))}"
        );
        builder.AppendLine(
            $"Équipes demandées : {(pr.RequestedTeams.Count == 0 ? "aucune" : string.Join(", ", pr.RequestedTeams.Select(value => DiscordText.Sanitize(value, 100))))}"
        );
        builder.AppendLine(
            $"Checks : {pr.Checks} · Commentaires : {pr.CommentCount} · Événements de review : {pr.ReviewEventCount}"
        );
        builder.AppendLine(
            $"Approbations : {(pr.Approvers.Count == 0 ? "aucune" : string.Join(", ", pr.Approvers.Select(value => DiscordText.Sanitize(value, 100))))} · Changements demandés : {(pr.ChangesRequestedBy.Count == 0 ? "aucun" : string.Join(", ", pr.ChangesRequestedBy.Select(value => DiscordText.Sanitize(value, 100))))}"
        );
        if (mentions.Count > 0)
            builder.AppendLine(string.Join(" ", mentions.Select(id => $"<@{id}>")));
        var marker = PullRequestMessageMarker.ForPullRequest(pr.RepositoryId, pr.Number);
        var visible = builder.ToString();
        return DiscordText.Truncate(visible, 1900 - marker.Length) + marker;
    }
}
