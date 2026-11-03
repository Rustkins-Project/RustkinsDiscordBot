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
                    && (row.State == "pending" || row.State == "failed")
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
                        && notification.Kind == "runner-online",
                    cancellationToken
                );
                if (recovery is not null && recovery.State is "pending" or "failed")
                    recovery.State = "cancelled";
                row.Offline = true;
                row.Episode++;
                row.ConsecutiveOffline = 0;
            }
            row.ConsecutiveOffline++;
            if (row.ConsecutiveOffline == offlineChecks)
                AddNotification(
                    subject,
                    row.Episode,
                    "runner-offline",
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
                    && notification.Kind == "runner-offline",
                cancellationToken
            );
            if (alert?.State == "completed")
                AddNotification(
                    subject,
                    row.Episode,
                    "runner-online",
                    runner.Name,
                    $"https://github.com/organizations/{Uri.EscapeDataString(runner.Organization)}/settings/actions/runners",
                    now
                );
            else if (alert is not null)
                alert.State = "cancelled";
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
                        && notification.Kind == "job-resolved",
                    cancellationToken
                );
                if (resolution is not null && resolution.State is "pending" or "failed")
                    resolution.State = "cancelled";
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
                        && notification.Kind == "job-queued",
                    cancellationToken
                )
            )
                AddNotification(
                    JobSubject(repository, job.Id),
                    row.Episode,
                    "job-queued",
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
                    && notification.Kind == "job-queued",
                cancellationToken
            );
            if (alert?.State == "completed" && notifyResolution)
                AddNotification(
                    JobSubject(repository, row.JobId),
                    row.Episode,
                    "job-resolved",
                    row.Name,
                    row.Url,
                    now
                );
            else if (alert is not null && alert.State is "pending" or "failed")
                alert.State = "cancelled";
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
            .Where(row => row.State == "pending" && row.NextAttemptAt <= now)
            .OrderBy(row => row.NextAttemptAt)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        return rows.Select(ToNotification).ToArray();
    }

    public async Task CompleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.InfrastructureNotifications.FindAsync([id], cancellationToken);
        if (row is null || row.State is not ("pending" or "failed"))
            return;
        row.State = "completed";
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
        if (row is null || row.State != "pending")
            return false;
        row.Attempts++;
        row.State = !retryable || row.Attempts >= 5 ? "failed" : "pending";
        row.NextAttemptAt =
            row.State == "pending" ? RetrySchedule.Next(now, row.Attempts, retryNotBefore) : now;
        row.LastError = errorCode[..Math.Min(errorCode.Length, 100)];
        await db.SaveChangesAsync(cancellationToken);
        return row.State == "failed";
    }

    private async Task<IReadOnlyList<InfrastructureNotification>> UnconfirmedAsync(
        string subject,
        CancellationToken cancellationToken
    ) =>
        (
            await db
                .InfrastructureNotifications.AsNoTracking()
                .Where(row =>
                    row.Subject == subject && (row.State == "pending" || row.State == "failed")
                )
                .ToListAsync(cancellationToken)
        )
            .Select(ToNotification)
            .ToArray();

    private void AddNotification(
        string subject,
        int episode,
        string kind,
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
                Kind = kind,
                Name = name,
                Url = url,
                CreatedAt = now,
                NextAttemptAt = now,
            }
        );

    private static InfrastructureNotification ToNotification(InfrastructureNotificationRow row) =>
        new(row.Id, row.Kind, row.Subject, row.Name, row.Url, row.CreatedAt);

    private static string RunnerSubject(string organization, long id) =>
        $"runner:{organization}:{id}";

    private static string JobSubject(string repository, long id) => $"job:{repository}:{id}";
}
