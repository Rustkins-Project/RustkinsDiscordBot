namespace RustkinsDiscordBot.Infrastructure.Persistence;

internal static class RetrySchedule
{
    public static DateTimeOffset Next(
        DateTimeOffset now,
        int attempts,
        DateTimeOffset? retryNotBefore
    )
    {
        var minutes = Math.Min(Math.Pow(2, attempts), 30);
        var jitter = 0.8 + Random.Shared.NextDouble() * 0.4;
        var scheduled = now.AddMinutes(minutes * jitter);
        return retryNotBefore > scheduled ? retryNotBefore.Value : scheduled;
    }
}
