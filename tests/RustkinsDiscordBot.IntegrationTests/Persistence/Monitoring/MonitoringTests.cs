using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Api.Monitoring;
using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Models;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Monitoring;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class MonitoringTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Runner_AlertsAfterTwoOfflineChecksAndOnceOnRecovery()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var runner = new MonitoredRunner("Rustkins", 17, "build-1", false);
        await database.ObserveRunnerAsync(runner, Start);
        Assert.Empty(await database.PendingAsync(Start));
        await database.ObserveRunnerAsync(runner, Start.AddMinutes(5));
        var offline = Assert.Single(await database.PendingAsync(Start.AddMinutes(5)));
        Assert.Equal(InfrastructureNotificationKind.RunnerOffline, offline.Kind);
        Assert.Contains("build-1", DiscordInfrastructureMessages.Format(offline));
        await database.CompleteAsync(offline.Id);
        await database.ObserveRunnerAsync(runner, Start.AddMinutes(10));
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(10)));
        await database.ObserveRunnerAsync(runner with { Online = true }, Start.AddMinutes(15));
        var online = Assert.Single(await database.PendingAsync(Start.AddMinutes(15)));
        Assert.Equal(InfrastructureNotificationKind.RunnerOnline, online.Kind);
        await database.CompleteAsync(online.Id);
        await database.ObserveRunnerAsync(runner with { Online = true }, Start.AddMinutes(20));
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(20)));
    }

    [Fact]
    public async Task Runner_RecoveryBeforeAlertPublication_CancelsOfflineAlert()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var runner = new MonitoredRunner("Rustkins", 17, "build-1", false);
        await database.ObserveRunnerAsync(runner, Start);
        await database.ObserveRunnerAsync(runner, Start.AddMinutes(5));
        await database.ObserveRunnerAsync(runner with { Online = true }, Start.AddMinutes(10));
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(10)));
        await using var db = database.Context();
        Assert.Equal("cancelled", (await db.InfrastructureNotifications.SingleAsync()).State);
    }

    [Fact]
    public async Task Runner_NewOfflineEpisode_CancelsUnsentRecoveryRetry()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var runner = new MonitoredRunner("Rustkins", 17, "build-1", false);
        await database.ObserveRunnerAsync(runner, Start);
        await database.ObserveRunnerAsync(runner, Start.AddMinutes(5));
        var alert = Assert.Single(await database.PendingAsync(Start.AddMinutes(5)));
        await database.CompleteAsync(alert.Id);
        await database.ObserveRunnerAsync(runner with { Online = true }, Start.AddMinutes(10));
        var recovery = Assert.Single(await database.PendingAsync(Start.AddMinutes(10)));
        await database.FailAsync(recovery.Id, Start.AddMinutes(10));

        await database.ObserveRunnerAsync(runner, Start.AddMinutes(15));
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(15)));
        await using (var db = database.Context())
            Assert.Equal(
                "cancelled",
                (await db.InfrastructureNotifications.FindAsync(recovery.Id))?.State
            );

        await database.ObserveRunnerAsync(runner, Start.AddMinutes(20));
        Assert.Equal(
            InfrastructureNotificationKind.RunnerOffline,
            Assert.Single(await database.PendingAsync(Start.AddMinutes(20))).Kind
        );
    }

    [Fact]
    public async Task QueuedJob_AlertsOncePerEpisodeAndCanReportResolution()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var job = new QueuedJob(
            81,
            "Rustkins/bot",
            "build",
            "https://github.com/Rustkins/bot/actions/runs/8/job/81"
        );
        await database.ObserveJobsAsync([job], Start);
        await database.ObserveJobsAsync([job], Start.AddMinutes(19));
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(19)));
        await database.ObserveJobsAsync([job], Start.AddMinutes(20));
        var alert = Assert.Single(await database.PendingAsync(Start.AddMinutes(20)));
        Assert.Equal(InfrastructureNotificationKind.JobQueued, alert.Kind);
        Assert.Contains(job.Name, DiscordInfrastructureMessages.Format(alert));
        Assert.Contains(job.Url, DiscordInfrastructureMessages.Format(alert));
        await database.CompleteAsync(alert.Id);
        await database.ObserveJobsAsync([job], Start.AddMinutes(25));
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(25)));
        await database.ObserveJobsAsync([], Start.AddMinutes(30), true);
        Assert.Equal(
            InfrastructureNotificationKind.JobResolved,
            Assert.Single(await database.PendingAsync(Start.AddMinutes(30))).Kind
        );
    }

    [Fact]
    public async Task QueuedJob_UnpublishedAlertIsCancelledWhenJobDisappears()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var job = new QueuedJob(
            81,
            "Rustkins/bot",
            "build",
            "https://github.com/Rustkins/bot/actions/runs/8/job/81"
        );
        await database.ObserveJobsAsync([job], Start);
        await database.ObserveJobsAsync([job], Start.AddMinutes(20));
        await database.ObserveJobsAsync([], Start.AddMinutes(25), true);
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(25)));
        await database.ObserveJobsAsync([job], Start.AddMinutes(30));
        await database.ObserveJobsAsync([job], Start.AddMinutes(50));
        Assert.Equal(
            InfrastructureNotificationKind.JobQueued,
            Assert.Single(await database.PendingAsync(Start.AddMinutes(50))).Kind
        );
    }

    [Fact]
    public async Task QueuedJob_RequeueCancelsUnsentResolution()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var job = new QueuedJob(
            81,
            "Rustkins/bot",
            "build",
            "https://github.com/Rustkins/bot/actions/runs/8/job/81"
        );
        await database.ObserveJobsAsync([job], Start);
        await database.ObserveJobsAsync([job], Start.AddMinutes(20));
        var alert = Assert.Single(await database.PendingAsync(Start.AddMinutes(20)));
        await database.CompleteAsync(alert.Id);
        await database.ObserveJobsAsync([], Start.AddMinutes(25), true);
        var resolution = Assert.Single(await database.PendingAsync(Start.AddMinutes(25)));
        await database.ObserveJobsAsync([job], Start.AddMinutes(30), true);
        await using var db = database.Context();
        Assert.Equal(
            "cancelled",
            (await db.InfrastructureNotifications.FindAsync(resolution.Id))?.State
        );
        Assert.Empty(await database.PendingAsync(Start.AddMinutes(30)));
    }

    [Fact]
    public async Task DiscordMarker_ReconcilesLostAcknowledgementBeforeRunnerRecovery()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var runner = new MonitoredRunner("Rustkins", 17, "build-1", false);
        await database.ObserveRunnerAsync(runner, Start);
        await database.ObserveRunnerAsync(runner, Start.AddMinutes(5));
        var alert = Assert.Single(await database.PendingAsync(Start.AddMinutes(5)));
        await using var db = database.Context();
        var messages = new ExistingMessages(alert.Id);
        var coordinator = new MonitoringCoordinator(new SqliteInfrastructureStore(db), messages);
        await coordinator.ObserveRunnerAsync(
            runner with
            {
                Online = true,
            },
            Start.AddMinutes(10),
            2,
            default
        );
        Assert.Equal(
            InfrastructureNotificationKind.RunnerOnline,
            Assert.Single(await database.PendingAsync(Start.AddMinutes(10))).Kind
        );
    }

    [Fact]
    public async Task DiscordMarker_ReconcilesQueuedJobBeforeResolution()
    {
        using var database = new Database();
        await database.MigrateAsync();
        var job = new QueuedJob(
            81,
            "Rustkins/bot",
            "build",
            "https://github.com/Rustkins/bot/actions/runs/8/job/81"
        );
        await database.ObserveJobsAsync([job], Start);
        await database.ObserveJobsAsync([job], Start.AddMinutes(20));
        var alert = Assert.Single(await database.PendingAsync(Start.AddMinutes(20)));
        await using var db = database.Context();
        var coordinator = new MonitoringCoordinator(
            new SqliteInfrastructureStore(db),
            new ExistingMessages(alert.Id)
        );
        await coordinator.ObserveJobsAsync(
            "Rustkins/bot",
            [],
            Start.AddMinutes(25),
            TimeSpan.FromMinutes(20),
            true,
            default
        );
        Assert.Equal(
            InfrastructureNotificationKind.JobResolved,
            Assert.Single(await database.PendingAsync(Start.AddMinutes(25))).Kind
        );
    }

    private sealed class ExistingMessages(Guid existingId) : IInfrastructureMessages
    {
        public Task<bool> ExistsAsync(
            InfrastructureNotification notification,
            CancellationToken cancellationToken
        ) => Task.FromResult(notification.Id == existingId);

        public Task SendAsync(
            InfrastructureNotification notification,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    private sealed class Database : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-monitoring-{Guid.NewGuid():N}.db"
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

        public async Task ObserveRunnerAsync(MonitoredRunner runner, DateTimeOffset now)
        {
            await using var db = Context();
            await new SqliteInfrastructureStore(db).ObserveRunnerAsync(runner, now, 2, default);
        }

        public async Task ObserveJobsAsync(
            IReadOnlyList<QueuedJob> jobs,
            DateTimeOffset now,
            bool resolution = false
        )
        {
            await using var db = Context();
            await new SqliteInfrastructureStore(db).ObserveJobsAsync(
                "Rustkins/bot",
                jobs,
                now,
                TimeSpan.FromMinutes(20),
                resolution,
                default
            );
        }

        public async Task<IReadOnlyList<InfrastructureNotification>> PendingAsync(
            DateTimeOffset now
        )
        {
            await using var db = Context();
            return await new SqliteInfrastructureStore(db).GetDueNotificationsAsync(now, default);
        }

        public async Task CompleteAsync(Guid id)
        {
            await using var db = Context();
            await new SqliteInfrastructureStore(db).CompleteAsync(id, default);
        }

        public async Task FailAsync(Guid id, DateTimeOffset now)
        {
            await using var db = Context();
            await new SqliteInfrastructureStore(db).FailAsync(
                id,
                now,
                "HttpRequestException",
                default
            );
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            File.Delete(_path);
        }
    }
}
