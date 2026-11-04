using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities;

public sealed class ActivityDigestCoordinator(
    IProjectActivitySource source,
    IActivityDigestMessages messages
)
{
    public async Task PublishAsync(
        DateOnly reportDate,
        DateTimeOffset now,
        TimeSpan recentPeriod,
        CancellationToken cancellationToken
    )
    {
        var recentSince = now.Subtract(recentPeriod);
        var activities = (await source.GetAsync(cancellationToken))
            .Where(activity => activity.IsActive || activity.UpdatedAt >= recentSince)
            .OrderBy(activity => activity.Profile, StringComparer.OrdinalIgnoreCase)
            .ThenBy(activity => activity.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        await messages.SendAsync(
            new ActivityDigest(reportDate, recentSince, activities),
            cancellationToken
        );
    }
}
