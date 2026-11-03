using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Reliability;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;

namespace RustkinsDiscordBot.Api.PullRequests;

public sealed class PullRequestWorker(
    IServiceScopeFactory scopes,
    IOptions<PullRequestOptions> options,
    ILogger<PullRequestWorker> logger,
    TimeProvider timeProvider
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), timeProvider);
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
                logger.LogError(exception, "Pull request worker cycle failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IPullRequestStore>();
        var coordinator = scope.ServiceProvider.GetRequiredService<PullRequestCoordinator>();
        var now = timeProvider.GetUtcNow();
        foreach (var pending in await store.GetDueAsync(now, cancellationToken))
        {
            try
            {
                await coordinator.SynchronizeAsync(pending.Key, cancellationToken);
                await store.CompleteAsync(pending.DeliveryId, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                logger.LogWarning(exception, "PR delivery {DeliveryId} failed", pending.DeliveryId);
                if (
                    await store.FailAsync(
                        pending.DeliveryId,
                        now,
                        failure.ErrorCode,
                        cancellationToken,
                        failure.Retryable,
                        failure.RetryNotBefore
                    )
                )
                    logger.LogError(
                        "PR delivery {DeliveryId} moved to the dead-letter queue",
                        pending.DeliveryId
                    );
            }
        }
        var settings = options.Value;
        foreach (
            var tracked in await store.GetReminderCandidatesAsync(
                now,
                settings.MaxAutomaticReminders,
                cancellationToken
            )
        )
        {
            try
            {
                await coordinator.RemindAsync(
                    tracked,
                    now,
                    TimeSpan.FromHours(settings.ReminderDelayHours),
                    TimeSpan.FromHours(settings.ReminderIntervalHours),
                    settings.MaxAutomaticReminders,
                    cancellationToken
                );
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    exception,
                    "PR reminder failed for {Repository} #{Number}",
                    tracked.Key.Repository,
                    tracked.Key.Number
                );
            }
        }
        foreach (var reminder in await store.GetPendingRemindersAsync(now, cancellationToken))
        {
            try
            {
                await coordinator.SendReminderAsync(reminder, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                logger.LogWarning(
                    exception,
                    "PR reminder delivery failed for {Repository} #{Number}",
                    reminder.Key.Repository,
                    reminder.Key.Number
                );
                if (
                    await store.FailReminderAsync(
                        reminder,
                        now,
                        cancellationToken,
                        failure.Retryable,
                        failure.RetryNotBefore
                    )
                )
                    logger.LogError(
                        "PR reminder for {Repository} #{Number} moved to the dead-letter queue",
                        reminder.Key.Repository,
                        reminder.Key.Number
                    );
            }
        }
    }
}
