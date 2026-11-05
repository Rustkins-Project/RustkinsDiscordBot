using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Api.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Domain.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.ContinuousIntegration;

namespace RustkinsDiscordBot.UnitTests;

public sealed class WorkflowNotificationTests
{
    [Fact]
    public void DiscordMessage_ContainsJobNamesAndLinkWithinLimit()
    {
        var notification = new WorkflowNotification(
            Guid.NewGuid(),
            Run(2, 1, "failure"),
            WorkflowNotificationKind.Failure,
            Enumerable
                .Range(0, 40)
                .Select(index => $"failed-job-{index}-" + new string('x', 100))
                .ToArray()
        );
        var content = DiscordWorkflowMessages.Format(notification);
        Assert.Contains("failed-job-0", content);
        Assert.Contains("https://github.com/Rustkins/bot/actions/runs/102", content);
        Assert.Contains("jobs (voir GitHub)", content);
        Assert.True(content.Length <= 2000);
        Assert.EndsWith($"[rustkins-ci:{notification.Id:N}]", content);
    }

    [Fact]
    public async Task FirstFailureAndRecovery_AreDurableAndIgnoreDuplicateOrOlderRuns()
    {
        using var database = new Database();
        await database.MigrateAsync();
        await database.ApplyAsync(Run(1, 1, "success"));
        Assert.Empty(await database.PendingAsync());

        var failed = Run(2, 1, "failure");
        await database.ApplyAsync(failed, ["build", "test"]);
        var alert = Assert.Single(await database.PendingAsync());
        Assert.Equal(WorkflowNotificationKind.Failure, alert.Kind);
        Assert.Equal(["build", "test"], alert.FailedJobs);
        await database.CompleteAsync(alert.Id);
        await database.ApplyAsync(Run(3, 1, "failure"), ["lint"]);
        Assert.Empty(await database.PendingAsync());

        await database.ApplyAsync(Run(4, 1, "success"));
        var recovery = Assert.Single(await database.PendingAsync());
        Assert.Equal(WorkflowNotificationKind.Recovery, recovery.Kind);
        await database.CompleteAsync(recovery.Id);
        await database.ApplyAsync(Run(2, 2, "failure"), ["old rerun"]);
        await database.ApplyAsync(Run(4, 1, "success"));
        Assert.Empty(await database.PendingAsync());
        await using var db = database.Context();
        Assert.Equal(2, await db.CiNotifications.CountAsync(row => row.State == "completed"));
        Assert.Equal(4, (await db.CiWorkflowStates.SingleAsync()).RunNumber);
    }

    [Fact]
    public async Task UnsentFailureAndCancelledRun_DoNotCreateFalseRecovery()
    {
        using var database = new Database();
        await database.MigrateAsync();
        await database.ApplyAsync(Run(1, 1, "failure"), ["build"]);
        await database.ApplyAsync(Run(2, 1, "cancelled"));
        Assert.Equal(
            WorkflowNotificationKind.Failure,
            Assert.Single(await database.PendingAsync()).Kind
        );
        await database.ApplyAsync(Run(3, 1, "success"));
        Assert.Empty(await database.PendingAsync());
        await using var db = database.Context();
        Assert.Single(
            await db.CiNotifications.Where(row => row.State == "cancelled").ToListAsync()
        );
        Assert.Equal("success", (await db.CiWorkflowStates.SingleAsync()).Conclusion);
    }

    [Fact]
    public async Task ObsoleteFailure_SkipsGitHubJobLookup()
    {
        using var database = new Database();
        await database.MigrateAsync();
        await database.ApplyAsync(Run(4, 1, "success"));
        await using var db = database.Context();
        var store = new SqliteWorkflowStore(db);
        var old = Run(2, 1, "failure");
        var id = Guid.NewGuid();
        await store.EnqueueAsync(id, old, default);
        var coordinator = new WorkflowCoordinator(store, new FailingJobs(), new UnusedMessages());
        await coordinator.ProcessDeliveryAsync(new PendingWorkflowDelivery(id, old), default);
        Assert.Equal("completed", (await db.CiWorkflowDeliveries.FindAsync(id))?.State);
        Assert.Empty(
            await store.GetDueNotificationsAsync(DateTimeOffset.UtcNow.AddMinutes(1), default)
        );
    }

    [Fact]
    public async Task QueuedNewerSuccess_HoldsUnsentFailureUntilTransitionIsApplied()
    {
        using var database = new Database();
        await database.MigrateAsync();
        await database.ApplyAsync(Run(1, 1, "failure"), ["build"]);
        await using var db = database.Context();
        var store = new SqliteWorkflowStore(db);
        var success = Run(2, 1, "success");
        var id = Guid.NewGuid();
        await store.EnqueueAsync(id, success, default);
        Assert.Empty(await database.PendingAsync());
        await store.ApplyAsync(new PendingWorkflowDelivery(id, success), [], default);
        Assert.Empty(await database.PendingAsync());
    }

    [Fact]
    public async Task DiscordMarker_ReconcilesUnconfirmedFailureAndRecoveryBeforeOppositeTransition()
    {
        using var database = new Database();
        await database.MigrateAsync();
        await database.ApplyAsync(Run(1, 1, "failure"), ["build"]);
        var failure = Assert.Single(await database.PendingAsync());
        var messages = new ExistingMessages();
        messages.MarkSent(failure.Id);

        await using (var db = database.Context())
        {
            var store = new SqliteWorkflowStore(db);
            var success = Run(2, 1, "success");
            var id = Guid.NewGuid();
            await store.EnqueueAsync(id, success, default);
            var coordinator = new WorkflowCoordinator(store, new StaticJobs(), messages);
            await coordinator.ProcessDeliveryAsync(
                new PendingWorkflowDelivery(id, success),
                default
            );
        }
        var recovery = Assert.Single(await database.PendingAsync());
        Assert.Equal(WorkflowNotificationKind.Recovery, recovery.Kind);
        messages.MarkSent(recovery.Id);

        await using (var db = database.Context())
        {
            var store = new SqliteWorkflowStore(db);
            var again = Run(3, 1, "failure");
            var id = Guid.NewGuid();
            await store.EnqueueAsync(id, again, default);
            var coordinator = new WorkflowCoordinator(store, new StaticJobs(), messages);
            await coordinator.ProcessDeliveryAsync(new PendingWorkflowDelivery(id, again), default);
        }
        var nextFailure = Assert.Single(await database.PendingAsync());
        Assert.Equal(WorkflowNotificationKind.Failure, nextFailure.Kind);
        await using var check = database.Context();
        Assert.Equal(2, await check.CiNotifications.CountAsync(row => row.State == "completed"));
    }

    private static WorkflowRun Run(int number, int attempt, string conclusion) =>
        new(
            42,
            "Rustkins/bot",
            9,
            "CI",
            "branch:main",
            "main",
            100 + number,
            number,
            attempt,
            conclusion,
            "abcdef123456",
            $"https://github.com/Rustkins/bot/actions/runs/{100 + number}"
        );

    private sealed class Database : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-ci-{Guid.NewGuid():N}.db"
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

        public async Task ApplyAsync(WorkflowRun run, IReadOnlyList<string>? jobs = null)
        {
            await using var db = Context();
            var store = new SqliteWorkflowStore(db);
            var id = Guid.NewGuid();
            Assert.True(await store.EnqueueAsync(id, run, default));
            await store.ApplyAsync(new PendingWorkflowDelivery(id, run), jobs ?? [], default);
        }

        public async Task<IReadOnlyList<WorkflowNotification>> PendingAsync()
        {
            await using var db = Context();
            return await new SqliteWorkflowStore(db).GetDueNotificationsAsync(
                DateTimeOffset.UtcNow.AddMinutes(1),
                default
            );
        }

        public async Task CompleteAsync(Guid id)
        {
            await using var db = Context();
            await new SqliteWorkflowStore(db).CompleteNotificationAsync(id, default);
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            File.Delete(_path);
        }
    }

    private sealed class FailingJobs : IWorkflowJobs
    {
        public Task<IReadOnlyList<string>> GetFailedJobsAsync(
            WorkflowRun run,
            CancellationToken cancellationToken
        ) => throw new InvalidOperationException("Obsolete runs must not fetch jobs.");
    }

    private sealed class UnusedMessages : IWorkflowMessages
    {
        public Task<bool> ExistsAsync(
            WorkflowNotification notification,
            CancellationToken cancellationToken
        ) => throw new InvalidOperationException("Obsolete runs must not read Discord messages.");

        public Task SendAsync(
            WorkflowNotification notification,
            CancellationToken cancellationToken
        ) => throw new InvalidOperationException("No notification should be sent.");
    }

    private sealed class ExistingMessages : IWorkflowMessages
    {
        private readonly HashSet<Guid> _sent = [];

        public void MarkSent(Guid id) => _sent.Add(id);

        public Task<bool> ExistsAsync(
            WorkflowNotification notification,
            CancellationToken cancellationToken
        ) => Task.FromResult(_sent.Contains(notification.Id));

        public Task SendAsync(
            WorkflowNotification notification,
            CancellationToken cancellationToken
        ) => throw new InvalidOperationException("Reconciliation must not send a message.");
    }

    private sealed class StaticJobs : IWorkflowJobs
    {
        public Task<IReadOnlyList<string>> GetFailedJobsAsync(
            WorkflowRun run,
            CancellationToken cancellationToken
        ) => Task.FromResult<IReadOnlyList<string>>(["build"]);
    }
}
