using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Operations;

namespace RustkinsDiscordBot.Infrastructure.Operations;

public sealed class SqliteDurableQueueOperations(BotDbContext db) : IDurableQueueOperations
{
    public async Task<IReadOnlyList<DurableQueueStatus>> GetStatusesAsync(
        CancellationToken cancellationToken
    )
    {
        var checkpoints = await db
            .DurableQueueCheckpoints.AsNoTracking()
            .ToDictionaryAsync(row => row.Name, row => row.LastSucceededAt, cancellationToken);
        return
        [
            await StatusAsync(
                DurableQueueNames.PullRequestDeliveries,
                db.GitHubDeliveries.Where(row => row.State == "pending")
                    .Select(row => row.NextAttemptAt),
                db.GitHubDeliveries.Where(row => row.State == "failed").Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.PullRequestReminders,
                db.PullRequestReminders.Where(row => row.State == "pending")
                    .Select(row => row.NextAttemptAt),
                db.PullRequestReminders.Where(row => row.State == "failed").Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.QuestionPublications,
                db.AgentQuestions.Where(row => row.PublicationState == "pending")
                    .Select(row => row.NextPublicationAttemptAt),
                db.AgentQuestions.Where(row => row.PublicationState == "failed").Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.QuestionAnswerNotices,
                db.AgentQuestions.Where(row => row.AnswerNoticeState == "pending")
                    .Select(row => row.NextAnswerNoticeAttemptAt),
                db.AgentQuestions.Where(row => row.AnswerNoticeState == "failed").Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.WorkflowDeliveries,
                db.CiWorkflowDeliveries.Where(row => row.State == "pending")
                    .Select(row => row.NextAttemptAt),
                db.CiWorkflowDeliveries.Where(row => row.State == "failed").Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.WorkflowNotifications,
                db.CiNotifications.Where(row => row.State == "pending")
                    .Select(row => row.NextAttemptAt),
                db.CiNotifications.Where(row => row.State == "failed").Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.InfrastructureNotifications,
                db.InfrastructureNotifications.Where(row => row.State == "pending")
                    .Select(row => row.NextAttemptAt),
                db.InfrastructureNotifications.Where(row => row.State == "failed").Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
        ];
    }

    public Task<int> RequeueFailedAsync(
        string queue,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) =>
        queue switch
        {
            DurableQueueNames.PullRequestDeliveries => db
                .GitHubDeliveries.Where(row => row.State == "failed")
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, "pending")
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.PullRequestReminders => db
                .PullRequestReminders.Where(row => row.State == "failed")
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, "pending")
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now),
                    cancellationToken
                ),
            DurableQueueNames.QuestionPublications => db
                .AgentQuestions.Where(row => row.PublicationState == "failed")
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.PublicationState, "pending")
                            .SetProperty(row => row.PublicationAttempts, 0)
                            .SetProperty(row => row.NextPublicationAttemptAt, now)
                            .SetProperty(row => row.PublicationError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.QuestionAnswerNotices => db
                .AgentQuestions.Where(row => row.AnswerNoticeState == "failed")
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.AnswerNoticeState, "pending")
                            .SetProperty(row => row.AnswerNoticeAttempts, 0)
                            .SetProperty(row => row.NextAnswerNoticeAttemptAt, now)
                            .SetProperty(row => row.AnswerNoticeError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.WorkflowDeliveries => db
                .CiWorkflowDeliveries.Where(row => row.State == "failed")
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, "pending")
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.WorkflowNotifications => db
                .CiNotifications.Where(row => row.State == "failed")
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, "pending")
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.InfrastructureNotifications => db
                .InfrastructureNotifications.Where(row => row.State == "failed")
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, "pending")
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            _ => throw new ArgumentOutOfRangeException(nameof(queue), queue, "Unknown queue."),
        };

    private static async Task<DurableQueueStatus> StatusAsync(
        string name,
        IQueryable<DateTimeOffset> pendingDeadlines,
        IQueryable<int> failedRows,
        IReadOnlyDictionary<string, DateTimeOffset> checkpoints,
        CancellationToken cancellationToken
    )
    {
        var pending = await pendingDeadlines.CountAsync(cancellationToken);
        var failed = await failedRows.CountAsync(cancellationToken);
        var oldest = await pendingDeadlines
            .OrderBy(deadline => deadline)
            .Select(deadline => (DateTimeOffset?)deadline)
            .FirstOrDefaultAsync(cancellationToken);
        return new DurableQueueStatus(
            name,
            pending,
            failed,
            oldest,
            checkpoints.GetValueOrDefault(name)
        );
    }
}
