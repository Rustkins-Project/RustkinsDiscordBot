using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Domain.ContinuousIntegration;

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
    Task<bool> FailDeliveryAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    );
    Task<IReadOnlyList<WorkflowNotification>> GetDueNotificationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<WorkflowNotification>> GetUnconfirmedNotificationsAsync(
        WorkflowRun run,
        WorkflowNotificationKind kind,
        CancellationToken cancellationToken
    );
    Task CompleteNotificationAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> FailNotificationAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    );
}
