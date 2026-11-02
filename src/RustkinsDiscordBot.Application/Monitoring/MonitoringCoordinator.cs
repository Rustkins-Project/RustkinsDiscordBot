using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.Application.Monitoring;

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
