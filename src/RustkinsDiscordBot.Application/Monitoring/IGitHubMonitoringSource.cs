namespace RustkinsDiscordBot.Application.Monitoring;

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
