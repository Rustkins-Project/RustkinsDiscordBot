using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration;

public sealed record PendingWorkflowDelivery(Guid Id, WorkflowRun Run);

public sealed record WorkflowNotification(
    Guid Id,
    WorkflowRun Run,
    string Kind,
    IReadOnlyList<string> FailedJobs
);

public interface IWorkflowStore
{
    Task<bool> EnqueueAsync(Guid deliveryId, WorkflowRun run, CancellationToken cancellationToken);
    Task<bool> IsObsoleteAsync(WorkflowRun run, CancellationToken cancellationToken);
    Task<IReadOnlyList<PendingWorkflowDelivery>> GetDueDeliveriesAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task ApplyAsync(
        PendingWorkflowDelivery delivery,
        IReadOnlyList<string> failedJobs,
        CancellationToken cancellationToken
    );
    Task FailDeliveryAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<WorkflowNotification>> GetDueNotificationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<WorkflowNotification>> GetUnconfirmedNotificationsAsync(
        WorkflowRun run,
        string kind,
        CancellationToken cancellationToken
    );
    Task CompleteNotificationAsync(Guid id, CancellationToken cancellationToken);
    Task FailNotificationAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken
    );
}

public interface IWorkflowJobs
{
    Task<IReadOnlyList<string>> GetFailedJobsAsync(
        WorkflowRun run,
        CancellationToken cancellationToken
    );
}

public interface IWorkflowMessages
{
    Task<bool> ExistsAsync(WorkflowNotification notification, CancellationToken cancellationToken);
    Task SendAsync(WorkflowNotification notification, CancellationToken cancellationToken);
}

public sealed class WorkflowCoordinator(
    IWorkflowStore store,
    IWorkflowJobs jobs,
    IWorkflowMessages messages
)
{
    public async Task ProcessDeliveryAsync(
        PendingWorkflowDelivery delivery,
        CancellationToken cancellationToken
    )
    {
        var obsolete = await store.IsObsoleteAsync(delivery.Run, cancellationToken);
        if (!obsolete)
        {
            var opposite = delivery.Run.Conclusion switch
            {
                "failure" => "recovery",
                "success" => "failure",
                _ => null,
            };
            if (opposite is not null)
                foreach (
                    var notification in await store.GetUnconfirmedNotificationsAsync(
                        delivery.Run,
                        opposite,
                        cancellationToken
                    )
                )
                    if (await messages.ExistsAsync(notification, cancellationToken))
                        await store.CompleteNotificationAsync(notification.Id, cancellationToken);
        }
        var failedJobs =
            delivery.Run.Conclusion == "failure" && !obsolete
                ? await jobs.GetFailedJobsAsync(delivery.Run, cancellationToken)
                : [];
        await store.ApplyAsync(delivery, failedJobs, cancellationToken);
    }

    public async Task SendNotificationAsync(
        WorkflowNotification notification,
        CancellationToken cancellationToken
    )
    {
        await messages.SendAsync(notification, cancellationToken);
        await store.CompleteNotificationAsync(notification.Id, cancellationToken);
    }
}
