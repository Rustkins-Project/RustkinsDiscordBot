using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Monitoring;
using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Models;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.UnitTests;

public sealed class MonitoringWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProcessAsync_ObservesAllTargetsAndSendsPendingNotifications()
    {
        var notification = Notification();
        var store = new Store { Notifications = [notification] };
        var source = new Source();
        var coordinator = new MonitoringCoordinator(store, new Messages());
        using var context = new WorkerTestContext(source, store, coordinator);

        await Worker(context).ProcessAsync(default);

        Assert.Equal([42L], store.ObservedRunners);
        Assert.Equal(["Rustkins/bot"], store.ObservedRepositories);
        Assert.Equal([notification.Id], store.Completed);
    }

    [Fact]
    public async Task ProcessAsync_IsolatesSourcesAndClassifiesNotificationFailures()
    {
        var notification = Notification();
        var store = new Store { Notifications = [notification] };
        var source = new Source
        {
            RunnerFailure = new HttpRequestException("runner offline"),
            JobsFailure = new InvalidOperationException("invalid payload"),
        };
        var coordinator = new MonitoringCoordinator(
            store,
            new Messages { Failure = new TimeoutException() }
        );
        using var context = new WorkerTestContext(source, store, coordinator);

        await Worker(context).ProcessAsync(default);

        Assert.Equal(1, source.RunnerCalls);
        Assert.Equal(1, source.JobCalls);
        Assert.Equal((notification.Id, "timeout", true), Assert.Single(store.Failures));
    }

    private static MonitoringWorker Worker(WorkerTestContext context) =>
        new(
            context.Scopes,
            Options.Create(
                new MonitoringOptions
                {
                    RunnerPollMinutes = 5,
                    RunnerOfflineConsecutiveChecks = 2,
                    QueuedJobThresholdMinutes = 20,
                    NotifyQueuedJobResolution = true,
                    Runners = [new MonitoredRunnerOptions { Organization = "Rustkins", Id = 42 }],
                }
            ),
            Options.Create(new GitHubOptions { AllowedRepositories = ["Rustkins/bot"] }),
            TestLogger<MonitoringWorker>.Instance,
            new FixedTimeProvider(Now)
        );

    private static InfrastructureNotification Notification() =>
        new(
            Guid.NewGuid(),
            InfrastructureNotificationKind.RunnerOffline,
            "runner:Rustkins:42",
            "runner-42",
            "https://github.com/organizations/Rustkins/settings/actions/runners/42"
        );

    private sealed class Source : IGitHubMonitoringSource
    {
        public Exception? RunnerFailure { get; init; }
        public Exception? JobsFailure { get; init; }
        public int RunnerCalls { get; private set; }
        public int JobCalls { get; private set; }

        public Task<MonitoredRunner> GetRunnerAsync(
            string organization,
            long id,
            CancellationToken cancellationToken
        )
        {
            RunnerCalls++;
            if (RunnerFailure is not null)
                throw RunnerFailure;
            return Task.FromResult(new MonitoredRunner(organization, id, "runner-42", true));
        }

        public Task<IReadOnlyList<QueuedJob>> GetQueuedJobsAsync(
            string repository,
            CancellationToken cancellationToken
        )
        {
            JobCalls++;
            if (JobsFailure is not null)
                throw JobsFailure;
            return Task.FromResult<IReadOnlyList<QueuedJob>>([
                new QueuedJob(7, repository, "tests", "https://github.com/job/7"),
            ]);
        }
    }

    private sealed class Messages : IInfrastructureMessages
    {
        public Exception? Failure { get; init; }

        public Task<bool> ExistsAsync(
            InfrastructureNotification notification,
            CancellationToken cancellationToken
        ) => Task.FromResult(false);

        public Task SendAsync(
            InfrastructureNotification notification,
            CancellationToken cancellationToken
        )
        {
            if (Failure is not null)
                throw Failure;
            return Task.CompletedTask;
        }
    }

    private sealed class Store : IInfrastructureStore
    {
        public IReadOnlyList<InfrastructureNotification> Notifications { get; init; } = [];
        public List<long> ObservedRunners { get; } = [];
        public List<string> ObservedRepositories { get; } = [];
        public List<Guid> Completed { get; } = [];
        public List<(Guid, string, bool)> Failures { get; } = [];

        public Task<
            IReadOnlyList<InfrastructureNotification>
        > GetUnconfirmedRunnerNotificationsAsync(
            string organization,
            long runnerId,
            CancellationToken cancellationToken
        ) => Task.FromResult<IReadOnlyList<InfrastructureNotification>>([]);

        public Task<IReadOnlyList<InfrastructureNotification>> GetUnconfirmedJobNotificationsAsync(
            string repository,
            CancellationToken cancellationToken
        ) => Task.FromResult<IReadOnlyList<InfrastructureNotification>>([]);

        public Task ObserveRunnerAsync(
            MonitoredRunner runner,
            DateTimeOffset now,
            int offlineChecks,
            CancellationToken cancellationToken
        )
        {
            ObservedRunners.Add(runner.Id);
            return Task.CompletedTask;
        }

        public Task ObserveJobsAsync(
            string repository,
            IReadOnlyList<QueuedJob> jobs,
            DateTimeOffset now,
            TimeSpan threshold,
            bool notifyResolution,
            CancellationToken cancellationToken
        )
        {
            ObservedRepositories.Add(repository);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<InfrastructureNotification>> GetDueNotificationsAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.FromResult(Notifications);

        public Task CompleteAsync(Guid id, CancellationToken cancellationToken)
        {
            Completed.Add(id);
            return Task.CompletedTask;
        }

        public Task<bool> FailAsync(
            Guid id,
            DateTimeOffset now,
            string errorCode,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        )
        {
            Failures.Add((id, errorCode, retryable));
            return Task.FromResult(true);
        }
    }
}
