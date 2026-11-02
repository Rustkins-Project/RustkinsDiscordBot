using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.Application.Monitoring.Contracts;

public interface IInfrastructureMessages
{
    Task<bool> ExistsAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    );
    Task SendAsync(InfrastructureNotification notification, CancellationToken cancellationToken);
}
