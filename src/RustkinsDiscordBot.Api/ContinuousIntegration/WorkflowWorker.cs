using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;

namespace RustkinsDiscordBot.Api.ContinuousIntegration;

public sealed class WorkflowWorker(IServiceScopeFactory scopes, ILogger<WorkflowWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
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
                    logger.LogError(exception, "Workflow notification cycle failed");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IWorkflowStore>();
        var coordinator = scope.ServiceProvider.GetRequiredService<WorkflowCoordinator>();
        var now = DateTimeOffset.UtcNow;
        foreach (var delivery in await store.GetDueDeliveriesAsync(now, cancellationToken))
        {
            try
            {
                await coordinator.ProcessDeliveryAsync(delivery, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    exception,
                    "Workflow delivery failed for {DeliveryId}",
                    delivery.Id
                );
                if (
                    await store.FailDeliveryAsync(
                        delivery.Id,
                        now,
                        exception.GetType().Name,
                        cancellationToken
                    )
                )
                    logger.LogError(
                        "Workflow delivery {DeliveryId} moved to the dead-letter queue",
                        delivery.Id
                    );
            }
        }
        foreach (var notification in await store.GetDueNotificationsAsync(now, cancellationToken))
        {
            try
            {
                await coordinator.SendNotificationAsync(notification, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    exception,
                    "Workflow notification failed for {NotificationId}",
                    notification.Id
                );
                if (
                    await store.FailNotificationAsync(
                        notification.Id,
                        now,
                        exception.GetType().Name,
                        cancellationToken
                    )
                )
                    logger.LogError(
                        "Workflow notification {NotificationId} moved to the dead-letter queue",
                        notification.Id
                    );
            }
        }
    }
}
