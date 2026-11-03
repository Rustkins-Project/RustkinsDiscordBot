using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Models;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Infrastructure.Operations;
using RustkinsDiscordBot.Infrastructure.Persistence;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.Infrastructure.Monitoring;

public sealed class SqliteInfrastructureStore(BotDbContext db, TimeProvider? timeProvider = null)
    : IInfrastructureStore
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<
        IReadOnlyList<InfrastructureNotification>
    > GetUnconfirmedRunnerNotificationsAsync(
        string organization,
        long runnerId,
        CancellationToken cancellationToken
    ) => await UnconfirmedAsync(RunnerSubject(organization, runnerId), cancellationToken);

    public async Task<
        IReadOnlyList<InfrastructureNotification>
    > GetUnconfirmedJobNotificationsAsync(string repository, CancellationToken cancellationToken) =>
        (
            await db
                .InfrastructureNotifications.AsNoTracking()
                .Where(row =>
                    row.Subject.StartsWith($"job:{repository}:")
                    && (
                        row.State == DurableQueueState.Pending.ToValue()
                        || row.State == DurableQueueState.Failed.ToValue()
                    )
                )
                .ToListAsync(cancellationToken)
        )
            .Select(ToNotification)
            .ToArray();

    public async Task ObserveRunnerAsync(
        MonitoredRunner runner,
        DateTimeOffset now,
        int offlineChecks,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var row = await db.MonitoredRunners.FindAsync(
            [runner.Organization, runner.Id],
            cancellationToken
        );
        if (row is null)
        {
            row = new MonitoredRunnerRow
            {
                Organization = runner.Organization,
                RunnerId = runner.Id,
            };
            db.MonitoredRunners.Add(row);
        }
        row.Name = runner.Name;
        var subject = RunnerSubject(runner.Organization, runner.Id);
        if (!runner.Online)
        {
            if (!row.Offline)
            {
                var recovery = await db.InfrastructureNotifications.SingleOrDefaultAsync(
                    notification =>
                        notification.Subject == subject
                        && notification.Episode == row.Episode
                        && notification.Kind
                            == InfrastructureNotificationKind.RunnerOnline.ToValue(),
                    cancellationToken
                );
                if (
                    recovery is not null
                    && (
                        recovery.State == DurableQueueState.Pending.ToValue()
                        || recovery.State == DurableQueueState.Failed.ToValue()
                    )
                )
                    recovery.State = DurableQueueState.Cancelled.ToValue();
                row.Offline = true;
                row.Episode++;
                row.ConsecutiveOffline = 0;
            }
            row.ConsecutiveOffline++;
            if (row.ConsecutiveOffline == offlineChecks)
                AddNotification(
                    subject,
                    row.Episode,
                    InfrastructureNotificationKind.RunnerOffline,
                    runner.Name,
                    $"https://github.com/organizations/{Uri.EscapeDataString(runner.Organization)}/settings/actions/runners",
                    now
                );
        }
        else if (row.Offline)
        {
            var alert = await db.InfrastructureNotifications.SingleOrDefaultAsync(
                notification =>
                    notification.Subject == subject
                    && notification.Episode == row.Episode
                    && notification.Kind == InfrastructureNotificationKind.RunnerOffline.ToValue(),
                cancellationToken
            );
            if (alert?.State == DurableQueueState.Completed.ToValue())
                AddNotification(
                    subject,
                    row.Episode,
                    InfrastructureNotificationKind.RunnerOnline,
                    runner.Name,
                    $"https://github.com/organizations/{Uri.EscapeDataString(runner.Organization)}/settings/actions/runners",
                    now
                );
            else if (alert is not null)
                alert.State = DurableQueueState.Cancelled.ToValue();
            row.Offline = false;
            row.ConsecutiveOffline = 0;
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ObserveJobsAsync(
        string repository,
        IReadOnlyList<QueuedJob> jobs,
        DateTimeOffset now,
        TimeSpan threshold,
        bool notifyResolution,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var existing = await db
            .QueuedJobs.Where(row => row.Repository == repository)
            .ToListAsync(cancellationToken);
        var seen = new HashSet<long>();
        foreach (var job in jobs)
        {
            if (!seen.Add(job.Id))
                continue;
            var row = existing.SingleOrDefault(candidate => candidate.JobId == job.Id);
            if (row is null)
            {
                row = new QueuedJobRow
                {
                    Repository = repository,
                    JobId = job.Id,
                    Episode = 1,
                    FirstSeenAt = now,
                    Active = true,
                };
                db.QueuedJobs.Add(row);
                existing.Add(row);
            }
            else if (!row.Active)
            {
                var resolution = await db.InfrastructureNotifications.SingleOrDefaultAsync(
                    notification =>
                        notification.Subject == JobSubject(repository, job.Id)
                        && notification.Episode == row.Episode
                        && notification.Kind
                            == InfrastructureNotificationKind.JobResolved.ToValue(),
                    cancellationToken
                );
                if (
                    resolution is not null
                    && (
                        resolution.State == DurableQueueState.Pending.ToValue()
                        || resolution.State == DurableQueueState.Failed.ToValue()
                    )
                )
                    resolution.State = DurableQueueState.Cancelled.ToValue();
                row.Active = true;
                row.Episode++;
                row.FirstSeenAt = now;
            }
            row.LastSeenAt = now;
            row.Name = job.Name;
            row.Url = job.Url;
            if (
                now - row.FirstSeenAt >= threshold
                && !await db.InfrastructureNotifications.AnyAsync(
                    notification =>
                        notification.Subject == JobSubject(repository, job.Id)
                        && notification.Episode == row.Episode
                        && notification.Kind == InfrastructureNotificationKind.JobQueued.ToValue(),
                    cancellationToken
                )
            )
                AddNotification(
                    JobSubject(repository, job.Id),
                    row.Episode,
                    InfrastructureNotificationKind.JobQueued,
                    job.Name,
                    job.Url,
                    now
                );
        }
        foreach (var row in existing.Where(row => row.Active && !seen.Contains(row.JobId)))
        {
            row.Active = false;
            var alert = await db.InfrastructureNotifications.SingleOrDefaultAsync(
                notification =>
                    notification.Subject == JobSubject(repository, row.JobId)
                    && notification.Episode == row.Episode
                    && notification.Kind == InfrastructureNotificationKind.JobQueued.ToValue(),
                cancellationToken
            );
            if (alert?.State == DurableQueueState.Completed.ToValue() && notifyResolution)
                AddNotification(
                    JobSubject(repository, row.JobId),
                    row.Episode,
                    InfrastructureNotificationKind.JobResolved,
                    row.Name,
                    row.Url,
                    now
                );
            else if (
                alert is not null
                && (
                    alert.State == DurableQueueState.Pending.ToValue()
                    || alert.State == DurableQueueState.Failed.ToValue()
                )
            )
                alert.State = DurableQueueState.Cancelled.ToValue();
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InfrastructureNotification>> GetDueNotificationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var rows = await db
            .InfrastructureNotifications.AsNoTracking()
            .Where(row =>
                row.State == DurableQueueState.Pending.ToValue() && row.NextAttemptAt <= now
            )
            .OrderBy(row => row.NextAttemptAt)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        return rows.Select(ToNotification).ToArray();
    }

    public async Task CompleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.InfrastructureNotifications.FindAsync([id], cancellationToken);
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
            DurableQueueNames.InfrastructureNotifications,
            row.SentAt.Value,
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    )
    {
        var row = await db.InfrastructureNotifications.FindAsync([id], cancellationToken);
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

    private async Task<IReadOnlyList<InfrastructureNotification>> UnconfirmedAsync(
        string subject,
        CancellationToken cancellationToken
    ) =>
        (
            await db
                .InfrastructureNotifications.AsNoTracking()
                .Where(row =>
                    row.Subject == subject
                    && (
                        row.State == DurableQueueState.Pending.ToValue()
                        || row.State == DurableQueueState.Failed.ToValue()
                    )
                )
                .ToListAsync(cancellationToken)
        )
            .Select(ToNotification)
            .ToArray();

    private void AddNotification(
        string subject,
        int episode,
        InfrastructureNotificationKind kind,
        string name,
        string url,
        DateTimeOffset now
    ) =>
        db.InfrastructureNotifications.Add(
            new InfrastructureNotificationRow
            {
                Id = Guid.NewGuid(),
                Subject = subject,
                Episode = episode,
                Kind = kind.ToValue(),
                Name = name,
                Url = url,
                CreatedAt = now,
                NextAttemptAt = now,
            }
        );

    private static InfrastructureNotification ToNotification(InfrastructureNotificationRow row) =>
        new(
            row.Id,
            InfrastructureNotificationKindValues.Parse(row.Kind),
            row.Subject,
            row.Name,
            row.Url,
            row.CreatedAt
        );

    private static string RunnerSubject(string organization, long id) =>
        $"runner:{organization}:{id}";

    private static string JobSubject(string repository, long id) => $"job:{repository}:{id}";
}
