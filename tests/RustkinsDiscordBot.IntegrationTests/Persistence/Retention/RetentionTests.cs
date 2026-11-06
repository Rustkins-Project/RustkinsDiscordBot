using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;
using RustkinsDiscordBot.Infrastructure.Retention;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class RetentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Cleanup_UsesConfiguredPeriodsAndPreservesPendingWorkAndActiveAlerts()
    {
        await using var database = new SqliteTestDatabase("retention");
        await database.MigrateAsync();
        var pendingDeliveryId = Guid.NewGuid();
        await using (var db = database.Context())
        {
            db.TrackedPullRequests.AddRange(
                new TrackedPrRow
                {
                    RepositoryId = 42,
                    Number = 1,
                    State = "closed",
                    ClosedAt = Now.AddDays(-100),
                },
                new TrackedPrRow
                {
                    RepositoryId = 42,
                    Number = 2,
                    State = "open",
                    CreatedAt = Now.AddDays(-100),
                },
                new TrackedPrRow
                {
                    RepositoryId = 42,
                    Number = 3,
                    State = "merged",
                },
                new TrackedPrRow
                {
                    RepositoryId = 42,
                    Number = 4,
                    State = "closed",
                    ClosedAt = Now.AddDays(-100),
                }
            );
            db.PullRequestReminders.Add(
                new PrReminderRow
                {
                    RepositoryId = 42,
                    Number = 1,
                    Ordinal = 1,
                }
            );
            db.GitHubDeliveries.AddRange(
                new GitHubDeliveryRow
                {
                    Id = Guid.NewGuid(),
                    RepositoryId = 42,
                    Number = 1,
                    State = "completed",
                    ReceivedAt = Now.AddDays(-8),
                },
                new GitHubDeliveryRow
                {
                    Id = pendingDeliveryId,
                    RepositoryId = 42,
                    Number = 4,
                    State = "pending",
                    ReceivedAt = Now.AddDays(-100),
                }
            );
            db.CiWorkflowDeliveries.Add(
                new CiWorkflowDeliveryRow
                {
                    Id = Guid.NewGuid(),
                    State = "completed",
                    ReceivedAt = Now.AddDays(-8),
                }
            );
            db.CiNotifications.AddRange(
                new CiNotificationRow
                {
                    Id = Guid.NewGuid(),
                    RunId = 1,
                    Kind = "failure",
                    State = "completed",
                    CreatedAt = Now.AddDays(-31),
                },
                new CiNotificationRow
                {
                    Id = Guid.NewGuid(),
                    RunId = 2,
                    Kind = "failure",
                    State = "failed",
                    CreatedAt = Now.AddDays(-31),
                }
            );
            db.MonitoredRunners.Add(
                new MonitoredRunnerRow
                {
                    Organization = "Rustkins",
                    RunnerId = 17,
                    Offline = true,
                    Episode = 1,
                }
            );
            db.QueuedJobs.Add(
                new QueuedJobRow
                {
                    Repository = "Rustkins/bot",
                    JobId = 81,
                    Active = true,
                    Episode = 1,
                }
            );
            db.InfrastructureNotifications.AddRange(
                Notification("runner:Rustkins:17", "runner-offline", "completed"),
                Notification("job:Rustkins/bot:81", "job-queued", "completed"),
                Notification("runner:Rustkins:18", "runner-offline", "completed"),
                Notification("runner:Rustkins:19", "runner-offline", "pending")
            );
            db.AuditEvents.AddRange(
                new AuditEventRow { Id = Guid.NewGuid(), OccurredAt = Now.AddDays(-91) },
                new AuditEventRow { Id = Guid.NewGuid(), OccurredAt = Now.AddDays(-89) }
            );
            db.AgentQuestions.Add(
                new AgentQuestionRow
                {
                    Id = Guid.NewGuid(),
                    RequestedBy = "alice",
                    IdempotencyKey = Guid.NewGuid(),
                    CreatedAt = Now.AddDays(-100),
                    PublicationState = "published",
                }
            );
            await db.SaveChangesAsync();
            await new SqliteRetentionStore(db).PruneAsync(Now, new RetentionOptions(), default);
        }
        await using var check = database.Context();
        Assert.Equal(
            [2, 3, 4],
            (
                await check
                    .TrackedPullRequests.OrderBy(row => row.Number)
                    .Select(row => row.Number)
                    .ToListAsync()
            )
        );
        Assert.Equal(
            Now,
            (await check.TrackedPullRequests.SingleAsync(row => row.Number == 3)).ClosedAt
        );
        Assert.Empty(await check.PullRequestReminders.ToListAsync());
        Assert.Equal(pendingDeliveryId, (await check.GitHubDeliveries.SingleAsync()).Id);
        Assert.Empty(await check.CiWorkflowDeliveries.ToListAsync());
        Assert.Equal("failed", (await check.CiNotifications.SingleAsync()).State);
        Assert.Equal(3, await check.InfrastructureNotifications.CountAsync());
        Assert.Equal(1, await check.AuditEvents.CountAsync());
        Assert.Equal(1, await check.AgentQuestions.CountAsync());
    }

    [Fact]
    public async Task Questions_AreDeletedOnlyWhenConfiguredAndNoNoticeIsPending()
    {
        await using var database = new SqliteTestDatabase("retention");
        await database.MigrateAsync();
        var answeredId = Guid.NewGuid();
        var pendingId = Guid.NewGuid();
        var recentlyAnsweredId = Guid.NewGuid();
        await using (var db = database.Context())
        {
            db.AgentQuestions.AddRange(
                new AgentQuestionRow
                {
                    Id = answeredId,
                    RequestedBy = "alice",
                    IdempotencyKey = Guid.NewGuid(),
                    CreatedAt = Now.AddDays(-31),
                    PublicationState = "published",
                    AnswerNoticeState = "completed",
                    Status = "answered",
                },
                new AgentQuestionRow
                {
                    Id = recentlyAnsweredId,
                    RequestedBy = "alice",
                    IdempotencyKey = Guid.NewGuid(),
                    CreatedAt = Now.AddDays(-31),
                    PublicationState = "published",
                    AnswerNoticeState = "completed",
                    Status = "answered",
                },
                new AgentQuestionRow
                {
                    Id = pendingId,
                    RequestedBy = "alice",
                    IdempotencyKey = Guid.NewGuid(),
                    CreatedAt = Now.AddDays(-31),
                    PublicationState = "published",
                    AnswerNoticeState = "pending",
                    Status = "answered",
                }
            );
            db.QuestionAnswers.AddRange(
                new QuestionAnswerRow { QuestionId = answeredId, ValidatedAt = Now.AddDays(-31) },
                new QuestionAnswerRow
                {
                    QuestionId = recentlyAnsweredId,
                    ValidatedAt = Now.AddDays(-1),
                }
            );
            await db.SaveChangesAsync();
            await new SqliteRetentionStore(db).PruneAsync(Now, new RetentionOptions(), default);
            Assert.Equal(3, await db.AgentQuestions.CountAsync());
            await new SqliteRetentionStore(db).PruneAsync(
                Now,
                new RetentionOptions { QuestionsDays = 30 },
                default
            );
        }
        await using var check = database.Context();
        var retained = await check.AgentQuestions.Select(row => row.Id).ToListAsync();
        Assert.Equal(2, retained.Count);
        Assert.Contains(pendingId, retained);
        Assert.Contains(recentlyAnsweredId, retained);
        Assert.Equal(recentlyAnsweredId, (await check.QuestionAnswers.SingleAsync()).QuestionId);
    }

    [Fact]
    public async Task LongerConfiguredPeriods_KeepHistoryPastDefaultCutoffs()
    {
        await using var database = new SqliteTestDatabase("retention");
        await database.MigrateAsync();
        await using (var db = database.Context())
        {
            db.TrackedPullRequests.Add(
                new TrackedPrRow
                {
                    RepositoryId = 42,
                    Number = 1,
                    State = "closed",
                    ClosedAt = Now.AddDays(-100),
                }
            );
            db.GitHubDeliveries.Add(
                new GitHubDeliveryRow
                {
                    Id = Guid.NewGuid(),
                    State = "completed",
                    ReceivedAt = Now.AddDays(-8),
                }
            );
            db.CiNotifications.Add(
                new CiNotificationRow
                {
                    Id = Guid.NewGuid(),
                    RunId = 1,
                    Kind = "failure",
                    State = "completed",
                    CreatedAt = Now.AddDays(-31),
                }
            );
            db.AuditEvents.Add(
                new AuditEventRow { Id = Guid.NewGuid(), OccurredAt = Now.AddDays(-91) }
            );
            await db.SaveChangesAsync();
            await new SqliteRetentionStore(db).PruneAsync(
                Now,
                new RetentionOptions
                {
                    ClosedPrDays = 120,
                    WebhookDeliveryDays = 10,
                    NotificationHistoryDays = 40,
                    AuditDays = 120,
                },
                default
            );
        }
        await using var check = database.Context();
        Assert.Equal(1, await check.TrackedPullRequests.CountAsync());
        Assert.Equal(1, await check.GitHubDeliveries.CountAsync());
        Assert.Equal(1, await check.CiNotifications.CountAsync());
        Assert.Equal(1, await check.AuditEvents.CountAsync());
    }

    [Fact]
    public async Task Cleanup_DeletesLargeHistoriesInBatchesWithoutTrackingRows()
    {
        await using var database = new SqliteTestDatabase("retention-volume");
        await database.MigrateAsync();
        await using (var seed = database.Context())
        {
            seed.AuditEvents.AddRange(
                Enumerable
                    .Range(0, 1_205)
                    .Select(index => new AuditEventRow
                    {
                        Id = Guid.NewGuid(),
                        Action = "retention-volume",
                        Reference = index.ToString(),
                        OccurredAt = Now.AddDays(-91),
                    })
            );
            seed.AuditEvents.Add(
                new AuditEventRow { Id = Guid.NewGuid(), OccurredAt = Now.AddDays(-1) }
            );
            seed.TrackedPullRequests.AddRange(
                Enumerable
                    .Range(1, 505)
                    .Select(number => new TrackedPrRow
                    {
                        RepositoryId = 42,
                        Number = number,
                        State = "closed",
                        ClosedAt = Now.AddDays(-100),
                    })
            );
            seed.PullRequestReminders.AddRange(
                Enumerable
                    .Range(1, 505)
                    .Select(number => new PrReminderRow
                    {
                        RepositoryId = 42,
                        Number = number,
                        Ordinal = 1,
                    })
            );
            await seed.SaveChangesAsync();
        }

        await using (var prune = database.Context())
        {
            Assert.Empty(prune.ChangeTracker.Entries());
            await new SqliteRetentionStore(prune).PruneAsync(Now, new RetentionOptions(), default);
            Assert.Empty(prune.ChangeTracker.Entries());
        }

        await using var check = database.Context();
        Assert.Equal(1, await check.AuditEvents.CountAsync());
        Assert.Equal(Now.AddDays(-1), (await check.AuditEvents.SingleAsync()).OccurredAt);
        Assert.Empty(await check.TrackedPullRequests.ToListAsync());
        Assert.Empty(await check.PullRequestReminders.ToListAsync());
    }

    [Fact]
    public async Task PullRequestBatch_RollsBackReminderDeletionWhenPullRequestDeletionFails()
    {
        await using var database = new SqliteTestDatabase("retention-atomic-pr-batch");
        await database.MigrateAsync();
        await using (var seed = database.Context())
        {
            seed.TrackedPullRequests.Add(
                new TrackedPrRow
                {
                    RepositoryId = 42,
                    Number = 1,
                    State = "closed",
                    ClosedAt = Now.AddDays(-100),
                }
            );
            seed.PullRequestReminders.Add(
                new PrReminderRow
                {
                    RepositoryId = 42,
                    Number = 1,
                    Ordinal = 1,
                }
            );
            await seed.SaveChangesAsync();
        }

        await using (var prune = database.Context(new FailPullRequestDeleteInterceptor()))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new SqliteRetentionStore(prune).PruneAsync(Now, new RetentionOptions(), default)
            );
        }

        await using var check = database.Context();
        Assert.Equal(1, await check.TrackedPullRequests.CountAsync());
        Assert.Equal(1, await check.PullRequestReminders.CountAsync());
    }

    [Fact]
    public async Task RetentionQueries_UseTheTimestampIndexes()
    {
        await using var database = new SqliteTestDatabase("retention-plans");
        await database.MigrateAsync();
        await using var db = database.Context();

        Assert.Contains(
            "IX_AuditEvents_OccurredAt",
            await ExplainAsync(
                db,
                """
                SELECT "Id" FROM "AuditEvents"
                WHERE "OccurredAt" < 0 LIMIT 500
                """
            )
        );
        Assert.Contains(
            "IX_GitHubDeliveries_ReceivedAt",
            await ExplainAsync(
                db,
                """
                SELECT "Id" FROM "GitHubDeliveries"
                WHERE "State" <> 'pending' AND "ReceivedAt" < 0 LIMIT 500
                """
            )
        );
        Assert.Contains(
            "IX_CiNotifications_State_CreatedAt",
            await ExplainAsync(
                db,
                """
                SELECT "Id" FROM "CiNotifications"
                WHERE "State" IN ('completed', 'cancelled') AND "CreatedAt" < 0 LIMIT 500
                """
            )
        );
    }

    private static InfrastructureNotificationRow Notification(
        string subject,
        string kind,
        string state
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            Subject = subject,
            Kind = kind,
            State = state,
            Episode = 1,
            CreatedAt = Now.AddDays(-31),
        };

    private static async Task<string> ExplainAsync(BotDbContext db, string query)
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + query;
        await using var reader = await command.ExecuteReaderAsync();
        var details = new List<string>();
        while (await reader.ReadAsync())
            details.Add(reader.GetString(3));
        return string.Join(Environment.NewLine, details);
    }

    private sealed class FailPullRequestDeleteInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.StartsWith(
                    "DELETE FROM \"TrackedPullRequests\"",
                    StringComparison.Ordinal
                )
            )
                throw new InvalidOperationException("Simulated pull-request deletion failure.");

            return ValueTask.FromResult(result);
        }
    }
}
