namespace RustkinsDiscordBot.Application.ContinuousIntegration;

public interface IWorkflowMessages
{
    Task<bool> ExistsAsync(WorkflowNotification notification, CancellationToken cancellationToken);
    Task SendAsync(WorkflowNotification notification, CancellationToken cancellationToken);
}
