using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Monitoring.Models;
using RustkinsDiscordBot.Domain.Questions;
using RustkinsDiscordBot.Infrastructure.Persistence;

namespace RustkinsDiscordBot.Infrastructure.Retention;

public sealed class SqliteRetentionStore(BotDbContext db)
{
    public async Task PruneAsync(
        DateTimeOffset now,
        RetentionOptions options,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var closedCutoff = now.AddDays(-options.ClosedPrDays);
        var tracked = await db
            .TrackedPullRequests.Where(row => row.State == "closed" || row.State == "merged")
            .ToListAsync(cancellationToken);
        var pendingPrDeliveries = await db
            .GitHubDeliveries.AsNoTracking()
            .Where(row => row.State == DurableQueueState.Pending.ToValue())
            .Select(row => new { row.RepositoryId, row.Number })
            .ToListAsync(cancellationToken);
        var pendingPrKeys = pendingPrDeliveries
            .Select(row => (row.RepositoryId, row.Number))
            .ToHashSet();
        var expiredPrs = new HashSet<(long RepositoryId, int Number)>();
        foreach (var row in tracked)
        {
            row.ClosedAt ??= now;
            if (
                row.ClosedAt < closedCutoff
                && !pendingPrKeys.Contains((row.RepositoryId, row.Number))
            )
            {
                expiredPrs.Add((row.RepositoryId, row.Number));
                db.TrackedPullRequests.Remove(row);
            }
        }
        if (expiredPrs.Count > 0)
        {
            var reminders = await db.PullRequestReminders.ToListAsync(cancellationToken);
            db.PullRequestReminders.RemoveRange(
                reminders.Where(row => expiredPrs.Contains((row.RepositoryId, row.Number)))
            );
        }

        var deliveryCutoff = now.AddDays(-options.WebhookDeliveryDays);
        var prDeliveries = await db
            .GitHubDeliveries.Where(row => row.State != DurableQueueState.Pending.ToValue())
            .ToListAsync(cancellationToken);
        db.GitHubDeliveries.RemoveRange(prDeliveries.Where(row => row.ReceivedAt < deliveryCutoff));
        var workflowDeliveries = await db
            .CiWorkflowDeliveries.Where(row => row.State != DurableQueueState.Pending.ToValue())
            .ToListAsync(cancellationToken);
        db.CiWorkflowDeliveries.RemoveRange(
            workflowDeliveries.Where(row => row.ReceivedAt < deliveryCutoff)
        );

        var historyCutoff = now.AddDays(-options.NotificationHistoryDays);
        var ciNotifications = await db
            .CiNotifications.Where(row =>
                row.State == DurableQueueState.Completed.ToValue()
                || row.State == DurableQueueState.Cancelled.ToValue()
            )
            .ToListAsync(cancellationToken);
        db.CiNotifications.RemoveRange(ciNotifications.Where(row => row.CreatedAt < historyCutoff));
        var activeRunnerSubjects = (
            await db
                .MonitoredRunners.AsNoTracking()
                .Where(row => row.Offline)
                .ToListAsync(cancellationToken)
        )
            .Select(row => ($"runner:{row.Organization}:{row.RunnerId}", row.Episode))
            .ToHashSet();
        var activeJobSubjects = (
            await db
                .QueuedJobs.AsNoTracking()
                .Where(row => row.Active)
                .ToListAsync(cancellationToken)
        )
            .Select(row => ($"job:{row.Repository}:{row.JobId}", row.Episode))
            .ToHashSet();
        var infraNotifications = await db
            .InfrastructureNotifications.Where(row =>
                row.State == DurableQueueState.Completed.ToValue()
                || row.State == DurableQueueState.Cancelled.ToValue()
            )
            .ToListAsync(cancellationToken);
        db.InfrastructureNotifications.RemoveRange(
            infraNotifications.Where(row =>
                row.CreatedAt < historyCutoff
                && !(
                    row.Kind == InfrastructureNotificationKind.RunnerOffline.ToValue()
                    && activeRunnerSubjects.Contains((row.Subject, row.Episode))
                )
                && !(
                    row.Kind == InfrastructureNotificationKind.JobQueued.ToValue()
                    && activeJobSubjects.Contains((row.Subject, row.Episode))
                )
            )
        );

        var auditCutoff = now.AddDays(-options.AuditDays);
        var auditEvents = await db.AuditEvents.ToListAsync(cancellationToken);
        db.AuditEvents.RemoveRange(auditEvents.Where(row => row.OccurredAt < auditCutoff));

        if (options.QuestionsDays > 0)
        {
            var questionCutoff = now.AddDays(-options.QuestionsDays);
            var questions = await db
                .AgentQuestions.Where(row =>
                    row.PublicationState != QuestionPublicationStatus.Pending.ToValue()
                    && row.AnswerNoticeState != QuestionAnswerNoticeState.Pending.ToValue()
                )
                .ToListAsync(cancellationToken);
            var answeredAt = (
                await db.QuestionAnswers.AsNoTracking().ToListAsync(cancellationToken)
            ).ToDictionary(row => row.QuestionId, row => row.ValidatedAt);
            db.AgentQuestions.RemoveRange(
                questions.Where(row =>
                    (
                        answeredAt.TryGetValue(row.Id, out var validatedAt)
                        && validatedAt > row.CreatedAt
                            ? validatedAt
                            : row.CreatedAt
                    ) < questionCutoff
                )
            );
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
