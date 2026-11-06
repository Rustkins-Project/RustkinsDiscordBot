using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Domain.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure.Operations;
using RustkinsDiscordBot.Infrastructure.Persistence;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.Infrastructure.ContinuousIntegration;

public sealed class SqliteWorkflowStore(BotDbContext db, TimeProvider? timeProvider = null)
    : IWorkflowStore
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<bool> IsObsoleteAsync(WorkflowRun run, CancellationToken cancellationToken)
    {
        var state = await db
            .CiWorkflowStates.AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.RepositoryId == run.RepositoryId
                    && row.WorkflowId == run.WorkflowId
                    && row.RefKey == run.RefKey,
                cancellationToken
            );
        return state is not null
            && new WorkflowCursor(
                state.RunNumber,
                state.Attempt,
                state.Conclusion is null ? null : WorkflowConclusionValues.Parse(state.Conclusion)
            ).HasSeen(run);
    }

    public async Task<bool> EnqueueAsync(
        Guid deliveryId,
        WorkflowRun run,
        CancellationToken cancellationToken
    )
    {
        if (await db.CiWorkflowDeliveries.AnyAsync(row => row.Id == deliveryId, cancellationToken))
            return false;
        var now = _timeProvider.GetUtcNow();
        db.CiWorkflowDeliveries.Add(
            new CiWorkflowDeliveryRow
            {
                Id = deliveryId,
                RepositoryId = run.RepositoryId,
                Repository = run.Repository,
                WorkflowId = run.WorkflowId,
                WorkflowName = run.WorkflowName,
                RefKey = run.RefKey,
                RefLabel = run.RefLabel,
                RunId = run.RunId,
                RunNumber = run.RunNumber,
                Attempt = run.Attempt,
                Conclusion = run.Conclusion.ToValue(),
                HeadSha = run.HeadSha,
                Url = run.Url,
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
            if (
                await db.CiWorkflowDeliveries.AnyAsync(
                    row => row.Id == deliveryId,
                    cancellationToken
                )
            )
                return false;
            throw;
        }
    }

    public async Task<IReadOnlyList<PendingWorkflowDelivery>> GetDueDeliveriesAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var rows = await db
            .CiWorkflowDeliveries.AsNoTracking()
            .Where(row =>
                row.State == DurableQueueState.Pending.ToValue() && row.NextAttemptAt <= now
            )
            .OrderBy(row => row.NextAttemptAt)
            .ThenBy(row => row.RunNumber)
            .ThenBy(row => row.Attempt)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        return rows.Select(row => new PendingWorkflowDelivery(row.Id, ToRun(row))).ToArray();
    }

    public async Task ApplyAsync(
        PendingWorkflowDelivery delivery,
        IReadOnlyList<string> failedJobs,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var row = await db.CiWorkflowDeliveries.FindAsync([delivery.Id], cancellationToken);
        if (row is null || row.State != DurableQueueState.Pending.ToValue())
            return;
        var run = delivery.Run;
        var state = await db.CiWorkflowStates.FindAsync(
            [run.RepositoryId, run.WorkflowId, run.RefKey],
            cancellationToken
        );
        var cursor = state is null
            ? new WorkflowCursor(0, 0, null)
            : new WorkflowCursor(
                state.RunNumber,
                state.Attempt,
                state.Conclusion is null ? null : WorkflowConclusionValues.Parse(state.Conclusion)
            );
        if (!cursor.HasSeen(run))
        {
            state ??= new CiWorkflowStateRow
            {
                RepositoryId = run.RepositoryId,
                WorkflowId = run.WorkflowId,
                RefKey = run.RefKey,
            };
            if (db.Entry(state).State == EntityState.Detached)
                db.CiWorkflowStates.Add(state);
            var kind = cursor.NotificationFor(run);
            if (kind is not null)
            {
                var opposite =
                    kind == WorkflowNotificationKind.Failure
                        ? WorkflowNotificationKind.Recovery
                        : WorkflowNotificationKind.Failure;
                var unsent = await db
                    .CiNotifications.Where(item =>
                        item.RepositoryId == run.RepositoryId
                        && item.WorkflowId == run.WorkflowId
                        && item.RefKey == run.RefKey
                        && item.Kind == opposite.ToValue()
                        && (
                            item.State == DurableQueueState.Pending.ToValue()
                            || item.State == DurableQueueState.Failed.ToValue()
                        )
                    )
                    .ToListAsync(cancellationToken);
                if (unsent.Count > 0)
                {
                    foreach (var item in unsent)
                        item.State = DurableQueueState.Cancelled.ToValue();
                }
                else
                    db.CiNotifications.Add(
                        ToNotificationRow(Guid.NewGuid(), run, kind.Value, failedJobs)
                    );
            }
            state.RunNumber = run.RunNumber;
            state.Attempt = run.Attempt;
            state.Conclusion = cursor.NextConclusion(run)?.ToValue();
        }
        row.State = DurableQueueState.Completed.ToValue();
        await DurableQueueCheckpoint.RecordAsync(
            db,
            DurableQueueNames.WorkflowDeliveries,
            _timeProvider.GetUtcNow(),
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> FailDeliveryAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    )
    {
        var row = await db.CiWorkflowDeliveries.FindAsync([id], cancellationToken);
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
        row.LastError = errorCode[..Math.Min(errorCode.Length, 100)];
        await db.SaveChangesAsync(cancellationToken);
        return row.State == DurableQueueState.Failed.ToValue();
    }

    public async Task<IReadOnlyList<WorkflowNotification>> GetDueNotificationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var rows = await db
            .CiNotifications.AsNoTracking()
            .Where(row =>
                row.State == DurableQueueState.Pending.ToValue() && row.NextAttemptAt <= now
            )
            .Where(row =>
                !db.CiWorkflowDeliveries.Any(delivery =>
                    delivery.State == DurableQueueState.Pending.ToValue()
                    && delivery.RepositoryId == row.RepositoryId
                    && delivery.WorkflowId == row.WorkflowId
                    && delivery.RefKey == row.RefKey
                    && (
                        delivery.RunNumber > row.RunNumber
                        || (delivery.RunNumber == row.RunNumber && delivery.Attempt > row.Attempt)
                    )
                )
            )
            .OrderBy(row => row.NextAttemptAt)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        return rows.Select(ToNotification).ToArray();
    }

    public async Task<IReadOnlyList<WorkflowNotification>> GetUnconfirmedNotificationsAsync(
        WorkflowRun run,
        WorkflowNotificationKind kind,
        CancellationToken cancellationToken
    ) =>
        (
            await db
                .CiNotifications.AsNoTracking()
                .Where(row =>
                    row.RepositoryId == run.RepositoryId
                    && row.WorkflowId == run.WorkflowId
                    && row.RefKey == run.RefKey
                    && row.Kind == kind.ToValue()
                    && (
                        row.State == DurableQueueState.Pending.ToValue()
                        || row.State == DurableQueueState.Failed.ToValue()
                    )
                )
                .ToListAsync(cancellationToken)
        )
            .Select(ToNotification)
            .ToArray();

    public async Task CompleteNotificationAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.CiNotifications.FindAsync([id], cancellationToken);
        if (
            row is null
            || (
                row.State != DurableQueueState.Pending.ToValue()
                && row.State != DurableQueueState.Failed.ToValue()
            )
        )
            return;
        row.State = DurableQueueState.Completed.ToValue();
        row.SentAt = _timeProvider.GetUtcNow();
        await DurableQueueCheckpoint.RecordAsync(
            db,
            DurableQueueNames.WorkflowNotifications,
            row.SentAt.Value,
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailNotificationAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    )
    {
        var row = await db.CiNotifications.FindAsync([id], cancellationToken);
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
        row.LastError = errorCode[..Math.Min(errorCode.Length, 100)];
        await db.SaveChangesAsync(cancellationToken);
        return row.State == DurableQueueState.Failed.ToValue();
    }

    private CiNotificationRow ToNotificationRow(
        Guid id,
        WorkflowRun run,
        WorkflowNotificationKind kind,
        IReadOnlyList<string> jobs
    )
    {
        var now = _timeProvider.GetUtcNow();
        return new CiNotificationRow
        {
            Id = id,
            RepositoryId = run.RepositoryId,
            Repository = run.Repository,
            WorkflowId = run.WorkflowId,
            WorkflowName = run.WorkflowName,
            RefKey = run.RefKey,
            RefLabel = run.RefLabel,
            RunId = run.RunId,
            RunNumber = run.RunNumber,
            Attempt = run.Attempt,
            Conclusion = run.Conclusion.ToValue(),
            HeadSha = run.HeadSha,
            Url = run.Url,
            Kind = kind.ToValue(),
            FailedJobsJson = JsonSerializer.Serialize(jobs),
            CreatedAt = now,
            NextAttemptAt = now,
        };
    }

    private static WorkflowRun ToRun(CiWorkflowDeliveryRow row) =>
        new(
            row.RepositoryId,
            row.Repository,
            row.WorkflowId,
            row.WorkflowName,
            row.RefKey,
            row.RefLabel,
            row.RunId,
            row.RunNumber,
            row.Attempt,
            WorkflowConclusionValues.Parse(row.Conclusion),
            row.HeadSha,
            row.Url
        );

    private static WorkflowRun ToRun(CiNotificationRow row) =>
        new(
            row.RepositoryId,
            row.Repository,
            row.WorkflowId,
            row.WorkflowName,
            row.RefKey,
            row.RefLabel,
            row.RunId,
            row.RunNumber,
            row.Attempt,
            WorkflowConclusionValues.Parse(row.Conclusion),
            row.HeadSha,
            row.Url
        );

    private static WorkflowNotification ToNotification(CiNotificationRow row) =>
        new(
            row.Id,
            ToRun(row),
            WorkflowNotificationKindValues.Parse(row.Kind),
            JsonSerializer.Deserialize<string[]>(row.FailedJobsJson) ?? [],
            row.CreatedAt
        );
}
