using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Reliability;
using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Api.Activities;

public sealed class ActivityDigestWorker(
    IServiceScopeFactory scopes,
    IOptions<ActivityDigestOptions> options,
    ILogger<ActivityDigestWorker> logger,
    TimeProvider timeProvider
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), timeProvider);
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
                    logger.LogError(exception, "Daily activity digest worker cycle failed");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        var configuration = options.Value;
        var now = timeProvider.GetUtcNow();
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(now, timeZone);
        var publicationTime = new TimeOnly(configuration.Hour, configuration.Minute);
        if (TimeOnly.FromDateTime(localNow.DateTime) < publicationTime)
            return;
        var localDate = DateOnly.FromDateTime(localNow.DateTime);
        var markerSince = DailyActivitySchedule.StartOfDay(localDate, timeZone);
        var windowEnd = DailyActivitySchedule.AtLocalTime(localDate, publicationTime, timeZone);
        var recentPeriod = TimeSpan.FromHours(configuration.RecentHours);
        var windowStart =
            configuration.RecentHours == 24
                ? DailyActivitySchedule.AtLocalTime(
                    localDate.AddDays(-1),
                    publicationTime,
                    timeZone
                )
                : TimeZoneInfo.ConvertTime(windowEnd.Subtract(recentPeriod), timeZone);
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IActivityDigestStore>();
        var coordinator = scope.ServiceProvider.GetRequiredService<ActivityDigestCoordinator>();
        while (
            await store.GetDueStageAsync(
                localDate,
                now,
                coordinator.SummaryEnabled,
                cancellationToken
            )
                is { } stage
        )
        {
            await store.StartAttemptAsync(localDate, stage, now, cancellationToken);
            try
            {
                if (stage == ActivityDigestStage.Publication)
                    await coordinator.PublishDigestAsync(
                        localDate,
                        now,
                        markerSince,
                        recentPeriod,
                        cancellationToken,
                        windowStart,
                        windowEnd
                    );
                else
                    await coordinator.PublishSummaryAsync(localDate, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                var deadLetter = await store.FailAttemptAsync(
                    localDate,
                    stage,
                    now,
                    TimeSpan.FromMinutes(configuration.RetryMinutes),
                    failure.ErrorCode,
                    failure.Retryable,
                    failure.RetryNotBefore,
                    cancellationToken
                );
                logger.LogWarning(
                    exception,
                    "Activity digest {Stage} failed for {ReportDate} ({ErrorCode}, retryable: {Retryable})",
                    stage,
                    localDate,
                    failure.ErrorCode,
                    failure.Retryable
                );
                if (deadLetter)
                    logger.LogError(
                        "Activity digest {Stage} for {ReportDate} moved to the dead-letter queue",
                        stage,
                        localDate
                    );
                break;
            }
        }
    }
}
