using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.Application.Monitoring.Contracts;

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
