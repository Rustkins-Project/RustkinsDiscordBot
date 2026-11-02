using RustkinsDiscordBot.Application.ContinuousIntegration.Models;

namespace RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;

public interface IWorkflowMessages
{
    Task<bool> ExistsAsync(WorkflowNotification notification, CancellationToken cancellationToken);
    Task SendAsync(WorkflowNotification notification, CancellationToken cancellationToken);
}
