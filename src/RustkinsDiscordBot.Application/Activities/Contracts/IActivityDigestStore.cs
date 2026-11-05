using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities.Contracts;

public interface IActivityDigestStore
{
    Task<StoredActivityDigest?> GetAsync(DateOnly reportDate, CancellationToken cancellationToken);

    Task<StoredActivityDigest> CreateAsync(
        ActivityDigest digest,
        CancellationToken cancellationToken
    );

    Task MarkPublishedAsync(DateOnly reportDate, CancellationToken cancellationToken);

    Task<ActivityDailySummary> SaveSummaryAsync(
        DateOnly reportDate,
        ActivityDailySummary summary,
        CancellationToken cancellationToken
    );

    Task MarkSummaryPublishedAsync(DateOnly reportDate, CancellationToken cancellationToken);
}
