using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Operations;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class DurableQueueOperationsTests
{
    [Fact]
    public async Task StatusesExposeFailedBacklogsAndRequeueIsIdempotentForEveryQueue()
    {
        using var database = new SqliteTestDatabase("operations");
        await database.MigrateAsync();
        var failedAt = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
        await using (var seed = database.Context())
        {
            seed.GitHubDeliveries.Add(
                new GitHubDeliveryRow
                {
                    Id = Guid.NewGuid(),
                    State = "failed",
                    Attempts = 5,
                    LastError = "DiscordException",
                    NextAttemptAt = failedAt,
                }
            );
            seed.PullRequestReminders.Add(
                new PrReminderRow
                {
                    RepositoryId = 1,
                    Number = 2,
                    Ordinal = 1,
                    State = "failed",
                    Attempts = 5,
                    NextAttemptAt = failedAt,
                }
            );
            seed.AgentQuestions.AddRange(
                Question("failed", "none", failedAt),
                Question("published", "failed", failedAt)
            );
            seed.CiWorkflowDeliveries.Add(
                new CiWorkflowDeliveryRow
                {
                    Id = Guid.NewGuid(),
                    State = "failed",
                    Attempts = 5,
                    LastError = "DiscordException",
                    NextAttemptAt = failedAt,
                }
            );
            seed.CiNotifications.Add(
                new CiNotificationRow
                {
                    Id = Guid.NewGuid(),
                    State = "failed",
                    Attempts = 5,
                    LastError = "DiscordException",
                    NextAttemptAt = failedAt,
                    Kind = "failure",
                }
            );
            seed.InfrastructureNotifications.Add(
                new InfrastructureNotificationRow
                {
                    Id = Guid.NewGuid(),
                    Subject = "runner:org:1",
                    Episode = 1,
                    Kind = "runner-offline",
                    State = "failed",
                    Attempts = 5,
                    LastError = "DiscordException",
                    NextAttemptAt = failedAt,
                }
            );
            seed.ActivityDigests.AddRange(
                new ActivityDigestRow
                {
                    ReportDate = "2026-11-03",
                    PayloadJson = "{}",
                    CreatedAt = failedAt,
                    PublicationState = "failed",
                    PublicationAttempts = 5,
                    PublicationLastAttemptedAt = failedAt,
                    PublicationError = "github_http_403",
                },
                new ActivityDigestRow
                {
                    ReportDate = "2026-11-02",
                    PayloadJson = "{}",
                    CreatedAt = failedAt.AddDays(-1),
                    PublishedAt = failedAt.AddDays(-1),
                    PublicationState = "completed",
                    SummaryState = "failed",
                    SummaryAttempts = 1,
                    SummaryLastAttemptedAt = failedAt,
                    SummaryError = "invalid_operation",
                }
            );
            await seed.SaveChangesAsync();
        }

        await using var db = database.Context();
        var operations = new SqliteDurableQueueOperations(db);
        var statuses = await operations.GetStatusesAsync(default);
        Assert.Equal(DurableQueueNames.All.Count, statuses.Count);
        Assert.All(statuses, status => Assert.Equal(1, status.Failed));
        var digestStatus = Assert.Single(
            statuses,
            status => status.Name == DurableQueueNames.ActivityDigestPublications
        );
        Assert.Equal(failedAt, digestStatus.LastAttemptedAt);
        Assert.Equal("github_http_403", digestStatus.LastError);
        var summaryStatus = Assert.Single(
            statuses,
            status => status.Name == DurableQueueNames.ActivitySummaryPublications
        );
        Assert.Equal(failedAt, summaryStatus.LastAttemptedAt);
        Assert.Equal("invalid_operation", summaryStatus.LastError);

        var requeuedAt = failedAt.AddHours(1);
        foreach (var queue in DurableQueueNames.All)
        {
            Assert.Equal(1, await operations.RequeueFailedAsync(queue, requeuedAt, default));
            Assert.Equal(0, await operations.RequeueFailedAsync(queue, requeuedAt, default));
        }
        db.ChangeTracker.Clear();
        statuses = await operations.GetStatusesAsync(default);
        Assert.All(
            statuses,
            status =>
            {
                Assert.Equal(0, status.Failed);
                Assert.Equal(1, status.Pending);
                Assert.Equal(requeuedAt, status.OldestPendingAt);
            }
        );
    }

    [Fact]
    public async Task SuccessfulCompletionUpdatesTheQueueCheckpoint()
    {
        using var database = new SqliteTestDatabase("operations");
        await database.MigrateAsync();
        var id = Guid.NewGuid();
        await using (var seed = database.Context())
        {
            seed.GitHubDeliveries.Add(
                new GitHubDeliveryRow
                {
                    Id = id,
                    State = "pending",
                    NextAttemptAt = DateTimeOffset.UtcNow,
                }
            );
            await seed.SaveChangesAsync();
        }

        await using var db = database.Context();
        await new SqlitePullRequestStore(db).CompleteAsync(id, default);
        var status = Assert.Single(
            await new SqliteDurableQueueOperations(db).GetStatusesAsync(default),
            item => item.Name == DurableQueueNames.PullRequestDeliveries
        );

        Assert.NotNull(status.LastSucceededAt);
        Assert.Equal(0, status.Pending);
    }

    [Fact]
    public async Task FifthFailureSignalsTheDeadLetterTransition()
    {
        using var database = new SqliteTestDatabase("operations");
        await database.MigrateAsync();
        var id = Guid.NewGuid();
        await using var db = database.Context();
        db.GitHubDeliveries.Add(
            new GitHubDeliveryRow
            {
                Id = id,
                State = "pending",
                NextAttemptAt = DateTimeOffset.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        var store = new SqlitePullRequestStore(db);

        for (var attempt = 1; attempt <= 5; attempt++)
            Assert.Equal(
                attempt == 5,
                await store.FailAsync(id, DateTimeOffset.UtcNow, "DiscordException", default)
            );

        Assert.Equal("failed", (await db.GitHubDeliveries.FindAsync(id))?.State);
    }

    [Fact]
    public async Task DeterministicFailureMovesDirectlyToDeadLetter()
    {
        using var database = new SqliteTestDatabase("operations");
        await database.MigrateAsync();
        var id = Guid.NewGuid();
        await using var db = database.Context();
        db.GitHubDeliveries.Add(
            new GitHubDeliveryRow
            {
                Id = id,
                State = "pending",
                NextAttemptAt = DateTimeOffset.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        var store = new SqlitePullRequestStore(db);

        Assert.True(
            await store.FailAsync(
                id,
                DateTimeOffset.UtcNow,
                "discord_http_403",
                default,
                retryable: false
            )
        );

        var row = await db.GitHubDeliveries.FindAsync(id);
        Assert.Equal("failed", row?.State);
        Assert.Equal(1, row?.Attempts);
        Assert.Equal("discord_http_403", row?.LastError);
    }

    [Fact]
    public async Task TransientFailureHonorsRetryNotBefore()
    {
        using var database = new SqliteTestDatabase("operations");
        await database.MigrateAsync();
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var retryAt = now.AddMinutes(10);
        await using var db = database.Context();
        db.GitHubDeliveries.Add(
            new GitHubDeliveryRow
            {
                Id = id,
                State = "pending",
                NextAttemptAt = now,
            }
        );
        await db.SaveChangesAsync();
        var store = new SqlitePullRequestStore(db);

        Assert.False(
            await store.FailAsync(id, now, "github_http_429", default, retryNotBefore: retryAt)
        );

        var row = await db.GitHubDeliveries.FindAsync(id);
        Assert.Equal("pending", row?.State);
        Assert.True(row?.NextAttemptAt >= retryAt);
    }

    private static AgentQuestionRow Question(
        string publicationState,
        string answerNoticeState,
        DateTimeOffset failedAt
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            IdempotencyKey = Guid.NewGuid(),
            RequestedBy = Guid.NewGuid().ToString("N"),
            PublicationState = publicationState,
            PublicationAttempts = publicationState == "failed" ? 5 : 0,
            PublicationError = publicationState == "failed" ? "DiscordException" : null,
            NextPublicationAttemptAt = failedAt,
            AnswerNoticeState = answerNoticeState,
            AnswerNoticeAttempts = answerNoticeState == "failed" ? 5 : 0,
            AnswerNoticeError = answerNoticeState == "failed" ? "DiscordException" : null,
            NextAnswerNoticeAttemptAt = failedAt,
        };
}
