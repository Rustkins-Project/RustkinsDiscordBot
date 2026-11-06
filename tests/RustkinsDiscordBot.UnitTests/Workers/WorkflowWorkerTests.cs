using RustkinsDiscordBot.Api.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.UnitTests;

public sealed class WorkflowWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProcessAsync_AppliesDeliveriesAndSendsNotifications()
    {
        var delivery = new PendingWorkflowDelivery(Guid.NewGuid(), Run());
        var notification = new WorkflowNotification(
            Guid.NewGuid(),
            Run(),
            WorkflowNotificationKind.Failure,
            ["tests"]
        );
        var store = new Store { Deliveries = [delivery], Notifications = [notification] };
        var coordinator = new WorkflowCoordinator(store, new Jobs(), new Messages());
        using var context = new WorkerTestContext(store, coordinator);

        await Worker(context).ProcessAsync(default);

        Assert.Equal([delivery.Id], store.Applied);
        Assert.Equal([notification.Id], store.CompletedNotifications);
    }

    [Fact]
    public async Task ProcessAsync_DeadLettersIndependentFailuresAndFinishesTheCycle()
    {
        var delivery = new PendingWorkflowDelivery(Guid.NewGuid(), Run());
        var notification = new WorkflowNotification(
            Guid.NewGuid(),
            Run(),
            WorkflowNotificationKind.Failure,
            []
        );
        var store = new Store { Deliveries = [delivery], Notifications = [notification] };
        var coordinator = new WorkflowCoordinator(
            store,
            new Jobs { Failure = new TimeoutException() },
            new Messages { Failure = new InvalidOperationException() }
        );
        using var context = new WorkerTestContext(store, coordinator);

        await Worker(context).ProcessAsync(default);

        Assert.Equal((delivery.Id, "timeout", true), Assert.Single(store.DeliveryFailures));
        Assert.Equal(
            (notification.Id, "invalid_operation", false),
            Assert.Single(store.NotificationFailures)
        );
    }

    private static WorkflowWorker Worker(WorkerTestContext context) =>
        new(context.Scopes, TestLogger<WorkflowWorker>.Instance, new FixedTimeProvider(Now));

    private static WorkflowRun Run() =>
        new(
            42,
            "Rustkins/bot",
            12,
            "CI",
            "refs/heads/main",
            "main",
            100,
            8,
            1,
            WorkflowConclusion.Failure,
            "abc",
            "https://github.com/Rustkins/bot/actions/runs/100"
        );

    private sealed class Jobs : IWorkflowJobs
    {
        public Exception? Failure { get; init; }

        public Task<IReadOnlyList<string>> GetFailedJobsAsync(
            WorkflowRun run,
            CancellationToken cancellationToken
        )
        {
            if (Failure is not null)
                throw Failure;
            return Task.FromResult<IReadOnlyList<string>>(["tests"]);
        }
    }

    private sealed class Messages : IWorkflowMessages
    {
        public Exception? Failure { get; init; }

        public Task<bool> ExistsAsync(
            WorkflowNotification notification,
            CancellationToken cancellationToken
        ) => Task.FromResult(false);

        public Task SendAsync(
            WorkflowNotification notification,
            CancellationToken cancellationToken
        )
        {
            if (Failure is not null)
                throw Failure;
            return Task.CompletedTask;
        }
    }

    private sealed class Store : IWorkflowStore
    {
        public IReadOnlyList<PendingWorkflowDelivery> Deliveries { get; init; } = [];
        public IReadOnlyList<WorkflowNotification> Notifications { get; init; } = [];
        public List<Guid> Applied { get; } = [];
        public List<Guid> CompletedNotifications { get; } = [];
        public List<(Guid, string, bool)> DeliveryFailures { get; } = [];
        public List<(Guid, string, bool)> NotificationFailures { get; } = [];

        public Task<bool> EnqueueAsync(
            Guid deliveryId,
            WorkflowRun run,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<bool> IsObsoleteAsync(WorkflowRun run, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<IReadOnlyList<PendingWorkflowDelivery>> GetDueDeliveriesAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.FromResult(Deliveries);

        public Task ApplyAsync(
            PendingWorkflowDelivery delivery,
            IReadOnlyList<string> failedJobs,
            CancellationToken cancellationToken
        )
        {
            Applied.Add(delivery.Id);
            return Task.CompletedTask;
        }

        public Task<bool> FailDeliveryAsync(
            Guid id,
            DateTimeOffset now,
            string errorCode,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        )
        {
            DeliveryFailures.Add((id, errorCode, retryable));
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<WorkflowNotification>> GetDueNotificationsAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.FromResult(Notifications);

        public Task<IReadOnlyList<WorkflowNotification>> GetUnconfirmedNotificationsAsync(
            WorkflowRun run,
            WorkflowNotificationKind kind,
            CancellationToken cancellationToken
        ) => Task.FromResult<IReadOnlyList<WorkflowNotification>>([]);

        public Task CompleteNotificationAsync(Guid id, CancellationToken cancellationToken)
        {
            CompletedNotifications.Add(id);
            return Task.CompletedTask;
        }

        public Task<bool> FailNotificationAsync(
            Guid id,
            DateTimeOffset now,
            string errorCode,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        )
        {
            NotificationFailures.Add((id, errorCode, retryable));
            return Task.FromResult(true);
        }
    }
}
