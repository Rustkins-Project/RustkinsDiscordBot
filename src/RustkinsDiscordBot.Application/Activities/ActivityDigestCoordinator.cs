using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities;

public sealed class ActivityDigestCoordinator(
    IProjectActivitySource source,
    IActivityDigestStore store,
    IActivityDigestMessages messages,
    IActivityDigestSummarizer summarizer,
    IActivitySummaryMessages summaryMessages
)
{
    public bool SummaryEnabled => summarizer.Enabled;

    public async Task PublishDigestAsync(
        DateOnly reportDate,
        DateTimeOffset now,
        DateTimeOffset markerSince,
        TimeSpan recentPeriod,
        CancellationToken cancellationToken,
        DateTimeOffset? windowStart = null,
        DateTimeOffset? windowEnd = null
    )
    {
        var stored = await store.GetAsync(reportDate, cancellationToken);
        if (stored is null)
        {
            var recentSince = windowStart ?? now.Subtract(recentPeriod);
            var recentUntil = windowEnd ?? now;
            var sourceActivities = await source.GetAsync(cancellationToken);
            var activities = sourceActivities
                .Where(activity =>
                    activity.IsActive
                    || activity.UpdatedAt >= recentSince && activity.UpdatedAt < recentUntil
                )
                .OrderBy(activity => activity.Profile, StringComparer.OrdinalIgnoreCase)
                .ThenBy(activity => activity.Title, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var profiles = sourceActivities
                .Select(activity => activity.Profile)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            stored = await store.CreateAsync(
                new ActivityDigest(
                    reportDate,
                    recentSince,
                    markerSince,
                    activities,
                    recentUntil,
                    profiles
                ),
                cancellationToken
            );
        }
        if (!stored.Published)
        {
            await messages.SendAsync(stored.Digest, cancellationToken);
            await store.MarkPublishedAsync(reportDate, cancellationToken);
        }
    }

    public async Task PublishSummaryAsync(DateOnly reportDate, CancellationToken cancellationToken)
    {
        var stored =
            await store.GetAsync(reportDate, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Activity digest '{reportDate:yyyy-MM-dd}' does not exist."
            );
        if (!summarizer.Enabled || stored.SummaryPublished)
            return;
        var summary = stored.Summary;
        if (summary is null)
        {
            summary = await summarizer.SummarizeAsync(stored.Digest, cancellationToken);
            summary = await store.SaveSummaryAsync(reportDate, summary, cancellationToken);
        }
        await summaryMessages.SendAsync(stored.Digest, summary, cancellationToken);
        await store.MarkSummaryPublishedAsync(reportDate, cancellationToken);
    }
}
