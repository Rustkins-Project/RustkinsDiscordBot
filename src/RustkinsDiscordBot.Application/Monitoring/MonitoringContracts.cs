namespace RustkinsDiscordBot.Application.Monitoring;

public sealed record MonitoredRunner(string Organization, long Id, string Name, bool Online);

public sealed record QueuedJob(long Id, string Repository, string Name, string Url);

public sealed record InfrastructureNotification(
    Guid Id,
    string Kind,
    string Subject,
    string Name,
    string Url
);

public interface IGitHubMonitoringSource
{
    Task<MonitoredRunner> GetRunnerAsync(
        string organization,
        long id,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<QueuedJob>> GetQueuedJobsAsync(
        string repository,
        CancellationToken cancellationToken
    );
}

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
    Task FailAsync(
        Guid id,
        DateTimeOffset now,
        string errorCode,
        CancellationToken cancellationToken
    );
}

public interface IInfrastructureMessages
{
    Task<bool> ExistsAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    );
    Task SendAsync(InfrastructureNotification notification, CancellationToken cancellationToken);
}

public sealed class MonitoringCoordinator(
    IInfrastructureStore store,
    IInfrastructureMessages messages
)
{
    public async Task ObserveRunnerAsync(
        MonitoredRunner runner,
        DateTimeOffset now,
        int offlineChecks,
        CancellationToken cancellationToken
    )
    {
        foreach (
            var notification in await store.GetUnconfirmedRunnerNotificationsAsync(
                runner.Organization,
                runner.Id,
                cancellationToken
            )
        )
            if (await messages.ExistsAsync(notification, cancellationToken))
                await store.CompleteAsync(notification.Id, cancellationToken);
        await store.ObserveRunnerAsync(runner, now, offlineChecks, cancellationToken);
    }

    public async Task ObserveJobsAsync(
        string repository,
        IReadOnlyList<QueuedJob> jobs,
        DateTimeOffset now,
        TimeSpan threshold,
        bool notifyResolution,
        CancellationToken cancellationToken
    )
    {
        foreach (
            var notification in await store.GetUnconfirmedJobNotificationsAsync(
                repository,
                cancellationToken
            )
        )
            if (await messages.ExistsAsync(notification, cancellationToken))
                await store.CompleteAsync(notification.Id, cancellationToken);
        await store.ObserveJobsAsync(
            repository,
            jobs,
            now,
            threshold,
            notifyResolution,
            cancellationToken
        );
    }

    public async Task SendAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    )
    {
        await messages.SendAsync(notification, cancellationToken);
        await store.CompleteAsync(notification.Id, cancellationToken);
    }
}
