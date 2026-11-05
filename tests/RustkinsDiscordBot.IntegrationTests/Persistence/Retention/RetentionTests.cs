using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
        await using var database = new Database();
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
        await using var database = new Database();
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
        await using var database = new Database();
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

    private sealed class Database : IAsyncDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-retention-{Guid.NewGuid():N}.db"
        );

        public BotDbContext Context() =>
            new(
                new DbContextOptionsBuilder<BotDbContext>()
                    .UseSqlite($"Data Source={_path}")
                    .Options
            );

        public async Task MigrateAsync()
        {
            await using var db = Context();
            await db.Database.MigrateAsync();
        }

        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            File.Delete(_path);
            return ValueTask.CompletedTask;
        }
    }
}
