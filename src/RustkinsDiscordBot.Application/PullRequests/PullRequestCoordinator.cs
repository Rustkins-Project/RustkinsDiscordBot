using System.Text;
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
        if (tracked.ReminderCount >= maximum || tracked.State != "open")
            return;
        if (
            now
            < (tracked.LastRemindedAt ?? tracked.CreatedAt)
                + (tracked.LastRemindedAt is null ? delay : interval)
        )
            return;

        var snapshot = await source.GetAsync(tracked.Key, cancellationToken);
        if (snapshot.State != "open" || snapshot.RequestedReviewers.Count == 0)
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
        if (snapshot.State == "open" && snapshot.RequestedReviewers.Count > 0)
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

    public static string Format(PullRequestSnapshot pr, IReadOnlyList<ulong> mentions)
    {
        var body = pr.Description?.Replace("@", "@​", StringComparison.Ordinal);
        if (body?.Length > 400)
            body = body[..400] + "…";
        var title = pr.Title.Replace("@", "@​", StringComparison.Ordinal);
        var builder = new StringBuilder();
        builder.AppendLine($"**{pr.Repository} #{pr.Number} — {title}**");
        builder.AppendLine($"{pr.Url}");
        builder.AppendLine($"Auteur : {pr.Author} · {pr.Head} → {pr.Base} · {pr.State}");
        if (!string.IsNullOrWhiteSpace(body))
            builder.AppendLine(body);
        builder.AppendLine(
            $"Reviewers demandés : {(pr.RequestedReviewers.Count == 0 ? "aucun" : string.Join(", ", pr.RequestedReviewers))}"
        );
        builder.AppendLine(
            $"Checks : {pr.Checks} · Commentaires : {pr.CommentCount} · Événements de review : {pr.ReviewEventCount}"
        );
        builder.AppendLine(
            $"Approbations : {(pr.Approvers.Count == 0 ? "aucune" : string.Join(", ", pr.Approvers))} · Changements demandés : {(pr.ChangesRequestedBy.Count == 0 ? "aucun" : string.Join(", ", pr.ChangesRequestedBy))}"
        );
        if (mentions.Count > 0)
            builder.AppendLine(string.Join(" ", mentions.Select(id => $"<@{id}>")));
        var marker = PullRequestMessageMarker.ForPullRequest(pr.RepositoryId, pr.Number);
        var visible = builder.ToString();
        return visible[..Math.Min(visible.Length, 1900 - marker.Length)] + marker;
    }
}
