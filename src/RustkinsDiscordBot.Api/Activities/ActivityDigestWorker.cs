using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.Activities.Configuration;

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
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZoneId);
        var localTime = new TimeOnly(options.Value.Hour, options.Value.Minute);
        DateOnly? lastSuccessfulDate = null;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var now = timeProvider.GetUtcNow();
                var localNow = TimeZoneInfo.ConvertTime(now, timeZone);
                var localDate = DateOnly.FromDateTime(localNow.DateTime);
                var due = TimeOnly.FromDateTime(localNow.DateTime) >= localTime;
                if (!due || lastSuccessfulDate == localDate)
                {
                    var next = DailyActivitySchedule.Next(now, localTime, timeZone);
                    await Task.Delay(next - now, timeProvider, stoppingToken);
                    continue;
                }
                try
                {
                    await ProcessAsync(stoppingToken);
                    lastSuccessfulDate = localDate;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Daily activity digest publication failed");
                    await Task.Delay(
                        TimeSpan.FromMinutes(options.Value.RetryMinutes),
                        timeProvider,
                        stoppingToken
                    );
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        var configuration = options.Value;
        var now = timeProvider.GetUtcNow();
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZoneId);
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
        var markerSince = DailyActivitySchedule.StartOfDay(localDate, timeZone);
        var publicationTime = new TimeOnly(configuration.Hour, configuration.Minute);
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
        await scope
            .ServiceProvider.GetRequiredService<ActivityDigestCoordinator>()
            .PublishAsync(
                localDate,
                now,
                markerSince,
                recentPeriod,
                cancellationToken,
                windowStart,
                windowEnd
            );
    }
}
