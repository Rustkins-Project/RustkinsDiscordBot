using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class DurableQueueQueryTests
{
    [Fact]
    public async Task PullRequestQueue_FiltersOrdersAndLimitsDueRows()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var now = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
        var due = Enumerable
            .Range(0, 30)
            .Select(index => Delivery(now.AddMinutes(index - 30), index))
            .ToArray();
        var future = Enumerable
            .Range(30, 10)
            .Select(index => Delivery(now.AddMinutes(index), index))
            .ToArray();
        await using (var seed = database.Context())
        {
            seed.GitHubDeliveries.AddRange(due.Concat(future));
            await seed.SaveChangesAsync();
        }

        await using var db = database.Context();
        var result = await new SqlitePullRequestStore(db).GetDueAsync(now, default);

        Assert.Equal(20, result.Count);
        Assert.Equal(due.Take(20).Select(row => row.Id), result.Select(item => item.DeliveryId));
    }

    [Fact]
    public async Task QueuePlans_UseCompositeStateAndDeadlineIndexes()
    {
        using var database = new Database();
        await database.MigrateAsync();
        await using var db = database.Context();
        await db.Database.OpenConnectionAsync();
        var cases = new[]
        {
            (
                "GitHubDeliveries",
                "State",
                "NextAttemptAt",
                "IX_GitHubDeliveries_State_NextAttemptAt"
            ),
            (
                "PullRequestReminders",
                "State",
                "NextAttemptAt",
                "IX_PullRequestReminders_State_NextAttemptAt"
            ),
            (
                "AgentQuestions",
                "PublicationState",
                "NextPublicationAttemptAt",
                "IX_AgentQuestions_PublicationState_NextPublicationAttemptAt"
            ),
            (
                "AgentQuestions",
                "AnswerNoticeState",
                "NextAnswerNoticeAttemptAt",
                "IX_AgentQuestions_AnswerNoticeState_NextAnswerNoticeAttemptAt"
            ),
            (
                "CiWorkflowDeliveries",
                "State",
                "NextAttemptAt",
                "IX_CiWorkflowDeliveries_State_NextAttemptAt"
            ),
            ("CiNotifications", "State", "NextAttemptAt", "IX_CiNotifications_State_NextAttemptAt"),
            (
                "InfrastructureNotifications",
                "State",
                "NextAttemptAt",
                "IX_InfrastructureNotifications_State_NextAttemptAt"
            ),
        };
        foreach (var (table, state, deadline, index) in cases)
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText =
                $"EXPLAIN QUERY PLAN SELECT * FROM \"{table}\" WHERE \"{state}\" = 'pending' AND \"{deadline}\" <= 1 ORDER BY \"{deadline}\" LIMIT 20";
            await using var reader = await command.ExecuteReaderAsync();
            var plan = new List<string>();
            while (await reader.ReadAsync())
                plan.Add(reader.GetString(3));
            Assert.Contains(plan, detail => detail.Contains(index, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Migration_PreservesExistingTextDeadlinesAsEpochValues()
    {
        using var database = new Database();
        await using (var old = database.Context())
        {
            await old.GetService<IMigrator>().MigrateAsync("20261101200538_RetentionAndAudit");
            await old.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO GitHubDeliveries
                    (Id, EventName, RepositoryId, Repository, Number, ReceivedAt, NextAttemptAt, Attempts, State)
                VALUES
                    ('11111111-1111-1111-1111-111111111111', 'pull_request', 42, 'Rustkins/bot', 7,
                     '2026-11-03 11:00:00+00:00', '2026-11-03 12:00:00+00:00', 0, 'pending');
                """
            );
        }

        await database.MigrateAsync();
        await using var db = database.Context();
        var due = await new SqlitePullRequestStore(db).GetDueAsync(
            new DateTimeOffset(2026, 11, 3, 12, 1, 0, TimeSpan.Zero),
            default
        );
        var storageType = await db
            .Database.SqlQueryRaw<string>(
                "SELECT typeof(NextAttemptAt) AS Value FROM GitHubDeliveries LIMIT 1"
            )
            .SingleAsync();

        Assert.Single(due);
        Assert.Equal("integer", storageType);
    }

    private static GitHubDeliveryRow Delivery(DateTimeOffset deadline, int index) =>
        new()
        {
            Id = Guid.NewGuid(),
            EventName = "pull_request",
            RepositoryId = 42,
            Repository = "Rustkins/bot",
            Number = index,
            ReceivedAt = deadline,
            NextAttemptAt = deadline,
        };

    private sealed class Database : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-queues-{Guid.NewGuid():N}.db"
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

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            File.Delete(_path);
        }
    }
}
