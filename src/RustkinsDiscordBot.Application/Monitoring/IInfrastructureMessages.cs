namespace RustkinsDiscordBot.Application.Monitoring;

public interface IInfrastructureMessages
{
    Task<bool> ExistsAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    );
    Task SendAsync(InfrastructureNotification notification, CancellationToken cancellationToken);
}
