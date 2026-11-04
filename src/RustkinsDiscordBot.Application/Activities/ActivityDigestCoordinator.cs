using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities;

public sealed class ActivityDigestCoordinator(
    IProjectActivitySource source,
    IActivityDigestStore store,
    IActivityDigestMessages messages
)
{
    public async Task PublishAsync(
        DateOnly reportDate,
        DateTimeOffset now,
        DateTimeOffset markerSince,
        TimeSpan recentPeriod,
        CancellationToken cancellationToken
    )
    {
        var stored = await store.GetAsync(reportDate, cancellationToken);
        if (stored is null)
        {
            var recentSince = now.Subtract(recentPeriod);
            var activities = (await source.GetAsync(cancellationToken))
                .Where(activity => activity.IsActive || activity.UpdatedAt >= recentSince)
                .OrderBy(activity => activity.Profile, StringComparer.OrdinalIgnoreCase)
                .ThenBy(activity => activity.Title, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            stored = await store.CreateAsync(
                new ActivityDigest(reportDate, recentSince, markerSince, activities),
                cancellationToken
            );
        }
        if (stored.Published)
            return;
        await messages.SendAsync(stored.Digest, cancellationToken);
        await store.MarkPublishedAsync(reportDate, cancellationToken);
    }
}
