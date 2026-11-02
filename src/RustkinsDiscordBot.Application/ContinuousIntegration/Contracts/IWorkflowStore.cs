using RustkinsDiscordBot.Domain.ContinuousIntegration;

using RustkinsDiscordBot.Application.ContinuousIntegration.Models;

namespace RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;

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
