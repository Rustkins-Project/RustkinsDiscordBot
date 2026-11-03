using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Reliability;
using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.Api.Monitoring;

public sealed class MonitoringWorker(
    IServiceScopeFactory scopes,
    IOptions<MonitoringOptions> monitoring,
    IOptions<GitHubOptions> github,
    ILogger<MonitoringWorker> logger,
    TimeProvider timeProvider
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromMinutes(monitoring.Value.RunnerPollMinutes),
            timeProvider
        );
        try
        {
            do
            {
                try
                {
                    await ProcessAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "GitHub monitoring cycle failed");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var source = scope.ServiceProvider.GetRequiredService<IGitHubMonitoringSource>();
        var coordinator = scope.ServiceProvider.GetRequiredService<MonitoringCoordinator>();
        var store = scope.ServiceProvider.GetRequiredService<IInfrastructureStore>();
        var now = timeProvider.GetUtcNow();
        foreach (var target in monitoring.Value.Runners)
            try
            {
                var runner = await source.GetRunnerAsync(
                    target.Organization,
                    target.Id,
                    cancellationToken
                );
                await coordinator.ObserveRunnerAsync(
                    runner,
                    now,
                    monitoring.Value.RunnerOfflineConsecutiveChecks,
                    cancellationToken
                );
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                logger.LogWarning(
                    exception,
                    "Runner observation failed for {Organization}/{RunnerId} ({ErrorCode}, retryable: {Retryable})",
                    target.Organization,
                    target.Id,
                    failure.ErrorCode,
                    failure.Retryable
                );
            }
        foreach (var repository in github.Value.AllowedRepositories)
            try
            {
                var jobs = await source.GetQueuedJobsAsync(repository, cancellationToken);
                await coordinator.ObserveJobsAsync(
                    repository,
                    jobs,
                    now,
                    TimeSpan.FromMinutes(monitoring.Value.QueuedJobThresholdMinutes),
                    monitoring.Value.NotifyQueuedJobResolution,
                    cancellationToken
                );
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                logger.LogWarning(
                    exception,
                    "Queued job observation failed for {Repository} ({ErrorCode}, retryable: {Retryable})",
                    repository,
                    failure.ErrorCode,
                    failure.Retryable
                );
            }
        foreach (var notification in await store.GetDueNotificationsAsync(now, cancellationToken))
            try
            {
                await coordinator.SendAsync(notification, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                logger.LogWarning(
                    exception,
                    "Infrastructure notification failed for {NotificationId}",
                    notification.Id
                );
                if (
                    await store.FailAsync(
                        notification.Id,
                        now,
                        failure.ErrorCode,
                        cancellationToken,
                        failure.Retryable,
                        failure.RetryNotBefore
                    )
                )
                    logger.LogError(
                        "Infrastructure notification {NotificationId} moved to the dead-letter queue",
                        notification.Id
                    );
            }
    }
}
