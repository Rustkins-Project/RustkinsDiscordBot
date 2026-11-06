using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Monitoring.Models;
using RustkinsDiscordBot.Domain.PullRequests;
using RustkinsDiscordBot.Domain.Questions;
using RustkinsDiscordBot.Infrastructure.Persistence;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.Infrastructure.Retention;

public sealed class SqliteRetentionStore(BotDbContext db)
{
    private const int BatchSize = 500;

    public async Task PruneAsync(
        DateTimeOffset now,
        RetentionOptions options,
        CancellationToken cancellationToken
    )
    {
        await db
            .TrackedPullRequests.Where(row =>
                (
                    row.State == PullRequestState.Closed.ToValue()
                    || row.State == PullRequestState.Merged.ToValue()
                )
                && row.ClosedAt == null
            )
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.ClosedAt, now),
                cancellationToken
            );
        var closedCutoff = now.AddDays(-options.ClosedPrDays);
        await DeletePullRequestsInBatchesAsync(closedCutoff, cancellationToken);

        var deliveryCutoff = now.AddDays(-options.WebhookDeliveryDays);
        await DeleteInBatchesAsync(
            db.GitHubDeliveries.Where(row =>
                row.State != DurableQueueState.Pending.ToValue() && row.ReceivedAt < deliveryCutoff
            ),
            cancellationToken
        );
        await DeleteInBatchesAsync(
            db.CiWorkflowDeliveries.Where(row =>
                row.State != DurableQueueState.Pending.ToValue() && row.ReceivedAt < deliveryCutoff
            ),
            cancellationToken
        );

        var historyCutoff = now.AddDays(-options.NotificationHistoryDays);
        await DeleteInBatchesAsync(
            db.CiNotifications.Where(row =>
                (
                    row.State == DurableQueueState.Completed.ToValue()
                    || row.State == DurableQueueState.Cancelled.ToValue()
                )
                && row.CreatedAt < historyCutoff
            ),
            cancellationToken
        );
        await DeleteInBatchesAsync(
            db.InfrastructureNotifications.Where(row =>
                (
                    row.State == DurableQueueState.Completed.ToValue()
                    || row.State == DurableQueueState.Cancelled.ToValue()
                )
                && row.CreatedAt < historyCutoff
                && !(
                    row.Kind == InfrastructureNotificationKind.RunnerOffline.ToValue()
                    && db.MonitoredRunners.Any(runner =>
                        runner.Offline
                        && runner.Episode == row.Episode
                        && row.Subject
                            == "runner:" + runner.Organization + ":" + runner.RunnerId.ToString()
                    )
                )
                && !(
                    row.Kind == InfrastructureNotificationKind.JobQueued.ToValue()
                    && db.QueuedJobs.Any(job =>
                        job.Active
                        && job.Episode == row.Episode
                        && row.Subject == "job:" + job.Repository + ":" + job.JobId.ToString()
                    )
                )
            ),
            cancellationToken
        );

        var auditCutoff = now.AddDays(-options.AuditDays);
        await DeleteInBatchesAsync(
            db.AuditEvents.Where(row => row.OccurredAt < auditCutoff),
            cancellationToken
        );

        if (options.QuestionsDays > 0)
        {
            var questionCutoff = now.AddDays(-options.QuestionsDays);
            await DeleteInBatchesAsync(
                db.AgentQuestions.Where(question =>
                    question.PublicationState != QuestionPublicationStatus.Pending.ToValue()
                    && question.AnswerNoticeState != QuestionAnswerNoticeState.Pending.ToValue()
                    && question.CreatedAt < questionCutoff
                    && !db.QuestionAnswers.Any(answer =>
                        answer.QuestionId == question.Id && answer.ValidatedAt >= questionCutoff
                    )
                ),
                cancellationToken
            );
        }
    }

    private static async Task DeleteInBatchesAsync<TEntity>(
        IQueryable<TEntity> query,
        CancellationToken cancellationToken
    )
        where TEntity : class
    {
        while (await query.Take(BatchSize).ExecuteDeleteAsync(cancellationToken) == BatchSize) { }
    }

    private async Task DeletePullRequestsInBatchesAsync(
        DateTimeOffset closedCutoff,
        CancellationToken cancellationToken
    )
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TEMP TABLE IF NOT EXISTS "RetentionPullRequestBatch" (
                    "RepositoryId" INTEGER NOT NULL,
                    "Number" INTEGER NOT NULL,
                    PRIMARY KEY ("RepositoryId", "Number")
                ) WITHOUT ROWID;
                """,
                cancellationToken
            );

            while (true)
            {
                await using var transaction = await db.Database.BeginTransactionAsync(
                    cancellationToken
                );
                await db.Database.ExecuteSqlRawAsync(
                    "DELETE FROM \"RetentionPullRequestBatch\";",
                    cancellationToken
                );

                var selected = await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "RetentionPullRequestBatch" ("RepositoryId", "Number")
                    SELECT "pullRequest"."RepositoryId", "pullRequest"."Number"
                    FROM "TrackedPullRequests" AS "pullRequest"
                    WHERE "pullRequest"."State" IN (
                        {PullRequestState.Closed.ToValue()},
                        {PullRequestState.Merged.ToValue()}
                    )
                      AND "pullRequest"."ClosedAt" < {closedCutoff.ToUnixTimeMilliseconds()}
                      AND NOT EXISTS (
                          SELECT 1
                          FROM "GitHubDeliveries" AS "delivery"
                          WHERE "delivery"."RepositoryId" = "pullRequest"."RepositoryId"
                            AND "delivery"."Number" = "pullRequest"."Number"
                            AND "delivery"."State" = {DurableQueueState.Pending.ToValue()}
                      )
                    ORDER BY "pullRequest"."RepositoryId", "pullRequest"."Number"
                    LIMIT {BatchSize};
                    """,
                    cancellationToken
                );

                if (selected == 0)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return;
                }

                await db.Database.ExecuteSqlRawAsync(
                    """
                    DELETE FROM "PullRequestReminders"
                    WHERE EXISTS (
                        SELECT 1
                        FROM "RetentionPullRequestBatch" AS "batch"
                        WHERE "batch"."RepositoryId" = "PullRequestReminders"."RepositoryId"
                          AND "batch"."Number" = "PullRequestReminders"."Number"
                    );
                    """,
                    cancellationToken
                );
                await db.Database.ExecuteSqlRawAsync(
                    """
                    DELETE FROM "TrackedPullRequests"
                    WHERE EXISTS (
                        SELECT 1
                        FROM "RetentionPullRequestBatch" AS "batch"
                        WHERE "batch"."RepositoryId" = "TrackedPullRequests"."RepositoryId"
                          AND "batch"."Number" = "TrackedPullRequests"."Number"
                    );
                    """,
                    cancellationToken
                );
                await transaction.CommitAsync(cancellationToken);

                if (selected < BatchSize)
                    return;
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
