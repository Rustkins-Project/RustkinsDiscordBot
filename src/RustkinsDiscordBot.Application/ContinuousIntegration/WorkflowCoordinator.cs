using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration;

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
            WorkflowNotificationKind? opposite = delivery.Run.Conclusion switch
            {
                WorkflowConclusion.Failure => WorkflowNotificationKind.Recovery,
                WorkflowConclusion.Success => WorkflowNotificationKind.Failure,
                _ => null,
            };
            if (opposite is not null)
                foreach (
                    var notification in await store.GetUnconfirmedNotificationsAsync(
                        delivery.Run,
                        opposite.Value,
                        cancellationToken
                    )
                )
                    if (await messages.ExistsAsync(notification, cancellationToken))
                        await store.CompleteNotificationAsync(notification.Id, cancellationToken);
        }
        var failedJobs =
            delivery.Run.Conclusion == WorkflowConclusion.Failure && !obsolete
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
