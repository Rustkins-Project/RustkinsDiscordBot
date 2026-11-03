using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.Application.Monitoring.Contracts;

public interface IInfrastructureStore
{
    Task<IReadOnlyList<InfrastructureNotification>> GetUnconfirmedRunnerNotificationsAsync(
        string organization,
        long runnerId,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<InfrastructureNotification>> GetUnconfirmedJobNotificationsAsync(
        string repository,
        CancellationToken cancellationToken
    );
    Task ObserveRunnerAsync(
        MonitoredRunner runner,
        DateTimeOffset now,
        int offlineChecks,
        CancellationToken cancellationToken
    );
    Task ObserveJobsAsync(
        string repository,
        IReadOnlyList<QueuedJob> jobs,
        DateTimeOffset now,
        TimeSpan threshold,
        bool notifyResolution,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<InfrastructureNotification>> GetDueNotificationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task CompleteAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> FailAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    );
}
