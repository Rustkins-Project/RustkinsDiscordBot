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
        var localDate = DateOnly.FromDateTime(localNow.DateTime);
        var scheduleCurrentPublication =
            TimeOnly.FromDateTime(localNow.DateTime) >= publicationTime;
        var recentPeriod = TimeSpan.FromHours(configuration.RecentHours);
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IActivityDigestStore>();
        var coordinator = scope.ServiceProvider.GetRequiredService<ActivityDigestCoordinator>();
        while (true)
        {
            var work = await store.GetDueStagesAsync(
                localDate,
                scheduleCurrentPublication,
                now,
                coordinator.SummaryEnabled,
                cancellationToken
            );
            if (work.Count == 0)
                break;
            foreach (var item in work)
            {
                var markerSince = DailyActivitySchedule.StartOfDay(item.ReportDate, timeZone);
                var windowEnd = DailyActivitySchedule.AtLocalTime(
                    item.ReportDate,
                    publicationTime,
                    timeZone
                );
                var windowStart =
                    configuration.RecentHours == 24
                        ? DailyActivitySchedule.AtLocalTime(
                            item.ReportDate.AddDays(-1),
                            publicationTime,
                            timeZone
                        )
                        : TimeZoneInfo.ConvertTime(windowEnd.Subtract(recentPeriod), timeZone);
                await store.StartAttemptAsync(item.ReportDate, item.Stage, now, cancellationToken);
                try
                {
                    if (item.Stage == ActivityDigestStage.Publication)
                        await coordinator.PublishDigestAsync(
                            item.ReportDate,
                            now,
                            markerSince,
                            recentPeriod,
                            cancellationToken,
                            windowStart,
                            windowEnd
                        );
                    else
                        await coordinator.PublishSummaryAsync(item.ReportDate, cancellationToken);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    var failure = ProviderFailureClassifier.Classify(exception);
                    var deadLetter = await store.FailAttemptAsync(
                        item.ReportDate,
                        item.Stage,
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
                        item.Stage,
                        item.ReportDate,
                        failure.ErrorCode,
                        failure.Retryable
                    );
                    if (deadLetter)
                        logger.LogError(
                            "Activity digest {Stage} for {ReportDate} moved to the dead-letter queue",
                            item.Stage,
                            item.ReportDate
                        );
                }
            }
        }
    }
}
