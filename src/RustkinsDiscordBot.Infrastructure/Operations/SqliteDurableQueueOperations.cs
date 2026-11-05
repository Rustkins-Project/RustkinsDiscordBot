using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Domain.Questions;
using RustkinsDiscordBot.Infrastructure.Persistence;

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
                db.GitHubDeliveries.Where(row => row.State == DurableQueueState.Pending.ToValue())
                    .Select(row => row.NextAttemptAt),
                db.GitHubDeliveries.Where(row => row.State == DurableQueueState.Failed.ToValue())
                    .Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.PullRequestReminders,
                db.PullRequestReminders.Where(row =>
                        row.State == DurableQueueState.Pending.ToValue()
                    )
                    .Select(row => row.NextAttemptAt),
                db.PullRequestReminders.Where(row =>
                        row.State == DurableQueueState.Failed.ToValue()
                    )
                    .Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.QuestionPublications,
                db.AgentQuestions.Where(row =>
                        row.PublicationState == QuestionPublicationStatus.Pending.ToValue()
                    )
                    .Select(row => row.NextPublicationAttemptAt),
                db.AgentQuestions.Where(row =>
                        row.PublicationState == QuestionPublicationStatus.Failed.ToValue()
                    )
                    .Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.QuestionAnswerNotices,
                db.AgentQuestions.Where(row =>
                        row.AnswerNoticeState == QuestionAnswerNoticeState.Pending.ToValue()
                    )
                    .Select(row => row.NextAnswerNoticeAttemptAt),
                db.AgentQuestions.Where(row =>
                        row.AnswerNoticeState == QuestionAnswerNoticeState.Failed.ToValue()
                    )
                    .Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.WorkflowDeliveries,
                db.CiWorkflowDeliveries.Where(row =>
                        row.State == DurableQueueState.Pending.ToValue()
                    )
                    .Select(row => row.NextAttemptAt),
                db.CiWorkflowDeliveries.Where(row =>
                        row.State == DurableQueueState.Failed.ToValue()
                    )
                    .Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.WorkflowNotifications,
                db.CiNotifications.Where(row => row.State == DurableQueueState.Pending.ToValue())
                    .Select(row => row.NextAttemptAt),
                db.CiNotifications.Where(row => row.State == DurableQueueState.Failed.ToValue())
                    .Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await StatusAsync(
                DurableQueueNames.InfrastructureNotifications,
                db.InfrastructureNotifications.Where(row =>
                        row.State == DurableQueueState.Pending.ToValue()
                    )
                    .Select(row => row.NextAttemptAt),
                db.InfrastructureNotifications.Where(row =>
                        row.State == DurableQueueState.Failed.ToValue()
                    )
                    .Select(_ => 1),
                checkpoints,
                cancellationToken
            ),
            await ActivityStatusAsync(false, cancellationToken),
            await ActivityStatusAsync(true, cancellationToken),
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
                .GitHubDeliveries.Where(row => row.State == DurableQueueState.Failed.ToValue())
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, DurableQueueState.Pending.ToValue())
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.PullRequestReminders => db
                .PullRequestReminders.Where(row => row.State == DurableQueueState.Failed.ToValue())
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, DurableQueueState.Pending.ToValue())
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now),
                    cancellationToken
                ),
            DurableQueueNames.QuestionPublications => db
                .AgentQuestions.Where(row =>
                    row.PublicationState == QuestionPublicationStatus.Failed.ToValue()
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(
                                row => row.PublicationState,
                                QuestionPublicationStatus.Pending.ToValue()
                            )
                            .SetProperty(row => row.PublicationAttempts, 0)
                            .SetProperty(row => row.NextPublicationAttemptAt, now)
                            .SetProperty(row => row.PublicationError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.QuestionAnswerNotices => db
                .AgentQuestions.Where(row =>
                    row.AnswerNoticeState == QuestionAnswerNoticeState.Failed.ToValue()
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(
                                row => row.AnswerNoticeState,
                                QuestionAnswerNoticeState.Pending.ToValue()
                            )
                            .SetProperty(row => row.AnswerNoticeAttempts, 0)
                            .SetProperty(row => row.NextAnswerNoticeAttemptAt, now)
                            .SetProperty(row => row.AnswerNoticeError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.WorkflowDeliveries => db
                .CiWorkflowDeliveries.Where(row => row.State == DurableQueueState.Failed.ToValue())
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, DurableQueueState.Pending.ToValue())
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.WorkflowNotifications => db
                .CiNotifications.Where(row => row.State == DurableQueueState.Failed.ToValue())
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, DurableQueueState.Pending.ToValue())
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.InfrastructureNotifications => db
                .InfrastructureNotifications.Where(row =>
                    row.State == DurableQueueState.Failed.ToValue()
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(row => row.State, DurableQueueState.Pending.ToValue())
                            .SetProperty(row => row.Attempts, 0)
                            .SetProperty(row => row.NextAttemptAt, now)
                            .SetProperty(row => row.LastError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.ActivityDigestPublications => db
                .ActivityDigests.Where(row =>
                    row.PublicationState == DurableQueueState.Failed.ToValue()
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(
                                row => row.PublicationState,
                                DurableQueueState.Pending.ToValue()
                            )
                            .SetProperty(row => row.PublicationAttempts, 0)
                            .SetProperty(row => row.PublicationNextAttemptAt, now)
                            .SetProperty(row => row.PublicationError, (string?)null),
                    cancellationToken
                ),
            DurableQueueNames.ActivitySummaryPublications => db
                .ActivityDigests.Where(row =>
                    row.SummaryState == DurableQueueState.Failed.ToValue()
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(
                                row => row.SummaryState,
                                DurableQueueState.Pending.ToValue()
                            )
                            .SetProperty(row => row.SummaryAttempts, 0)
                            .SetProperty(row => row.SummaryNextAttemptAt, now)
                            .SetProperty(row => row.SummaryError, (string?)null),
                    cancellationToken
                ),
            _ => throw new ArgumentOutOfRangeException(nameof(queue), queue, "Unknown queue."),
        };

    private async Task<DurableQueueStatus> ActivityStatusAsync(
        bool summary,
        CancellationToken cancellationToken
    )
    {
        var name = summary
            ? DurableQueueNames.ActivitySummaryPublications
            : DurableQueueNames.ActivityDigestPublications;
        if (summary)
        {
            var pendingRows = db.ActivityDigests.Where(row =>
                row.SummaryState == DurableQueueState.Pending.ToValue()
            );
            var lastAttempt = await db
                .ActivityDigests.AsNoTracking()
                .Where(row => row.SummaryLastAttemptedAt != null)
                .OrderByDescending(row => row.SummaryLastAttemptedAt)
                .Select(row => new { row.SummaryLastAttemptedAt, row.SummaryError })
                .FirstOrDefaultAsync(cancellationToken);
            return new DurableQueueStatus(
                name,
                await pendingRows.CountAsync(cancellationToken),
                await db.ActivityDigests.CountAsync(
                    row => row.SummaryState == DurableQueueState.Failed.ToValue(),
                    cancellationToken
                ),
                await pendingRows
                    .Where(row => row.SummaryNextAttemptAt != null)
                    .OrderBy(row => row.SummaryNextAttemptAt)
                    .Select(row => row.SummaryNextAttemptAt)
                    .FirstOrDefaultAsync(cancellationToken),
                await db
                    .ActivityDigests.AsNoTracking()
                    .Where(row => row.SummaryPublishedAt != null)
                    .OrderByDescending(row => row.ReportDate)
                    .Select(row => row.SummaryPublishedAt)
                    .FirstOrDefaultAsync(cancellationToken),
                lastAttempt?.SummaryLastAttemptedAt,
                lastAttempt?.SummaryError
            );
        }
        else
        {
            var pendingRows = db.ActivityDigests.Where(row =>
                row.PublicationState == DurableQueueState.Pending.ToValue()
            );
            var lastAttempt = await db
                .ActivityDigests.AsNoTracking()
                .Where(row => row.PublicationLastAttemptedAt != null)
                .OrderByDescending(row => row.PublicationLastAttemptedAt)
                .Select(row => new { row.PublicationLastAttemptedAt, row.PublicationError })
                .FirstOrDefaultAsync(cancellationToken);
            return new DurableQueueStatus(
                name,
                await pendingRows.CountAsync(cancellationToken),
                await db.ActivityDigests.CountAsync(
                    row => row.PublicationState == DurableQueueState.Failed.ToValue(),
                    cancellationToken
                ),
                await pendingRows
                    .Where(row => row.PublicationNextAttemptAt != null)
                    .OrderBy(row => row.PublicationNextAttemptAt)
                    .Select(row => row.PublicationNextAttemptAt)
                    .FirstOrDefaultAsync(cancellationToken),
                await db
                    .ActivityDigests.AsNoTracking()
                    .Where(row => row.PublishedAt != null)
                    .OrderByDescending(row => row.ReportDate)
                    .Select(row => row.PublishedAt)
                    .FirstOrDefaultAsync(cancellationToken),
                lastAttempt?.PublicationLastAttemptedAt,
                lastAttempt?.PublicationError
            );
        }
    }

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
