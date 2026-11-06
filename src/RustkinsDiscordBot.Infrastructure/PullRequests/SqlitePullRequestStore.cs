using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Domain.PullRequests;
using RustkinsDiscordBot.Infrastructure.Operations;
using RustkinsDiscordBot.Infrastructure.Persistence;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.Infrastructure.PullRequests;

public sealed class SqlitePullRequestStore(BotDbContext db, TimeProvider? timeProvider = null)
    : IPullRequestStore
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<bool> EnqueueAsync(
        Guid deliveryId,
        string eventName,
        PullRequestKey key,
        CancellationToken cancellationToken
    )
    {
        if (await db.GitHubDeliveries.AnyAsync(row => row.Id == deliveryId, cancellationToken))
            return false;
        var now = _timeProvider.GetUtcNow();
        db.GitHubDeliveries.Add(
            new GitHubDeliveryRow
            {
                Id = deliveryId,
                EventName = eventName,
                RepositoryId = key.RepositoryId,
                Repository = key.Repository,
                Number = key.Number,
                ReceivedAt = now,
                NextAttemptAt = now,
            }
        );
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.GitHubDeliveries.AnyAsync(row => row.Id == deliveryId, cancellationToken))
                return false;
            throw;
        }
    }

    public async Task<IReadOnlyList<PendingPullRequest>> GetDueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) =>
        await db
            .GitHubDeliveries.AsNoTracking()
            .Where(row =>
                row.State == DurableQueueState.Pending.ToValue() && row.NextAttemptAt <= now
            )
            .OrderBy(row => row.NextAttemptAt)
            .Take(20)
            .Select(row => new PendingPullRequest(
                row.Id,
                new PullRequestKey(row.RepositoryId, row.Repository, row.Number)
            ))
            .ToArrayAsync(cancellationToken);

    public async Task<TrackedPullRequest?> FindAsync(
        PullRequestKey key,
        CancellationToken cancellationToken
    )
    {
        var row = await db
            .TrackedPullRequests.AsNoTracking()
            .SingleOrDefaultAsync(
                row => row.RepositoryId == key.RepositoryId && row.Number == key.Number,
                cancellationToken
            );
        return row is null ? null : ToModel(row);
    }

    public async Task SaveAsync(TrackedPullRequest tracked, CancellationToken cancellationToken)
    {
        var row = await db.TrackedPullRequests.SingleOrDefaultAsync(
            item =>
                item.RepositoryId == tracked.Key.RepositoryId && item.Number == tracked.Key.Number,
            cancellationToken
        );
        if (row is null)
        {
            row = new TrackedPrRow
            {
                RepositoryId = tracked.Key.RepositoryId,
                Number = tracked.Key.Number,
            };
            db.TrackedPullRequests.Add(row);
        }
        row.Repository = tracked.Key.Repository;
        row.DiscordChannelId = checked((long?)tracked.DiscordChannelId);
        row.DiscordMessageId = checked((long?)tracked.DiscordMessageId);
        row.State = tracked.State.ToValue();
        row.CreatedAt = tracked.CreatedAt;
        row.ClosedAt = tracked.State is PullRequestState.Closed or PullRequestState.Merged
            ? row.ClosedAt ?? _timeProvider.GetUtcNow()
            : null;
        row.LastRemindedAt = tracked.LastRemindedAt;
        row.ReminderCount = tracked.ReminderCount;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task CompleteAsync(Guid deliveryId, CancellationToken cancellationToken)
    {
        var row = await db.GitHubDeliveries.FindAsync([deliveryId], cancellationToken);
        if (row is null)
            return;
        row.State = DurableQueueState.Completed.ToValue();
        await DurableQueueCheckpoint.RecordAsync(
            db,
            DurableQueueNames.PullRequestDeliveries,
            _timeProvider.GetUtcNow(),
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailAsync(
        Guid deliveryId,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    )
    {
        var row = await db.GitHubDeliveries.FindAsync([deliveryId], cancellationToken);
        if (row is null || row.State != DurableQueueState.Pending.ToValue())
            return false;
        row.Attempts++;
        row.State = (
            !retryable || row.Attempts >= 5 ? DurableQueueState.Failed : DurableQueueState.Pending
        ).ToValue();
        row.NextAttemptAt =
            row.State == DurableQueueState.Pending.ToValue()
                ? RetrySchedule.Next(now, row.Attempts, retryNotBefore)
                : now;
        row.LastError = error[..Math.Min(error.Length, 500)];
        await db.SaveChangesAsync(cancellationToken);
        return row.State == DurableQueueState.Failed.ToValue();
    }

    public async Task<IReadOnlyList<TrackedPullRequest>> GetReminderCandidatesAsync(
        DateTimeOffset now,
        int maxReminders,
        CancellationToken cancellationToken
    ) =>
        (
            await db
                .TrackedPullRequests.AsNoTracking()
                .Where(row =>
                    row.State == PullRequestState.Open.ToValue() && row.ReminderCount < maxReminders
                )
                .ToListAsync(cancellationToken)
        )
            .Select(ToModel)
            .ToArray();

    public async Task<bool> ReserveReminderAsync(
        PullRequestKey key,
        int ordinal,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var tracked = await db.TrackedPullRequests.SingleAsync(
            row => row.RepositoryId == key.RepositoryId && row.Number == key.Number,
            cancellationToken
        );
        if (tracked.ReminderCount != ordinal - 1)
            return false;
        db.PullRequestReminders.Add(
            new PrReminderRow
            {
                RepositoryId = key.RepositoryId,
                Number = key.Number,
                Ordinal = ordinal,
                ReservedAt = now,
                NextAttemptAt = now,
            }
        );
        tracked.ReminderCount = ordinal;
        tracked.LastRemindedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<PendingReminder>> GetPendingRemindersAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var rows = await db
            .PullRequestReminders.AsNoTracking()
            .Where(row =>
                row.State == DurableQueueState.Pending.ToValue() && row.NextAttemptAt <= now
            )
            .OrderBy(row => row.NextAttemptAt)
            .Take(20)
            .Join(
                db.TrackedPullRequests.AsNoTracking(),
                reminder => new { reminder.RepositoryId, reminder.Number },
                tracked => new { tracked.RepositoryId, tracked.Number },
                (reminder, tracked) =>
                    new
                    {
                        tracked.RepositoryId,
                        tracked.Repository,
                        tracked.Number,
                        reminder.Ordinal,
                    }
            )
            .ToArrayAsync(cancellationToken);
        return rows.Select(row => new PendingReminder(
                new PullRequestKey(row.RepositoryId, row.Repository, row.Number),
                row.Ordinal
            ))
            .ToArray();
    }

    public async Task CompleteReminderAsync(
        PendingReminder reminder,
        CancellationToken cancellationToken
    )
    {
        var row = await db.PullRequestReminders.FindAsync(
            [reminder.Key.RepositoryId, reminder.Key.Number, reminder.Ordinal],
            cancellationToken
        );
        if (row is null)
            return;
        row.State = DurableQueueState.Completed.ToValue();
        row.SentAt = _timeProvider.GetUtcNow();
        await DurableQueueCheckpoint.RecordAsync(
            db,
            DurableQueueNames.PullRequestReminders,
            row.SentAt.Value,
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailReminderAsync(
        PendingReminder reminder,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    )
    {
        var row = await db.PullRequestReminders.FindAsync(
            [reminder.Key.RepositoryId, reminder.Key.Number, reminder.Ordinal],
            cancellationToken
        );
        if (row is null || row.State != DurableQueueState.Pending.ToValue())
            return false;
        row.Attempts++;
        row.State = (
            !retryable || row.Attempts >= 5 ? DurableQueueState.Failed : DurableQueueState.Pending
        ).ToValue();
        row.NextAttemptAt =
            row.State == DurableQueueState.Pending.ToValue()
                ? RetrySchedule.Next(now, row.Attempts, retryNotBefore)
                : now;
        await db.SaveChangesAsync(cancellationToken);
        return row.State == DurableQueueState.Failed.ToValue();
    }

    private static TrackedPullRequest ToModel(TrackedPrRow row) =>
        new(
            new PullRequestKey(row.RepositoryId, row.Repository, row.Number),
            row.DiscordChannelId is long channelId ? checked((ulong)channelId) : null,
            row.DiscordMessageId is long id ? checked((ulong)id) : null,
            PullRequestStateValues.Parse(row.State),
            row.CreatedAt,
            row.LastRemindedAt,
            row.ReminderCount
        );
}
