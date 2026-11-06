using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities.Contracts;

public interface IActivityDigestStore
{
    Task<IReadOnlyList<ActivityDigestWorkItem>> GetDueStagesAsync(
        DateOnly currentReportDate,
        bool scheduleCurrentPublication,
        DateTimeOffset now,
        bool summaryEnabled,
        CancellationToken cancellationToken
    );

    Task StartAttemptAsync(
        DateOnly reportDate,
        ActivityDigestStage stage,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<bool> FailAttemptAsync(
        DateOnly reportDate,
        ActivityDigestStage stage,
        DateTimeOffset now,
        TimeSpan retryDelay,
        string error,
        bool retryable,
        DateTimeOffset? retryNotBefore,
        CancellationToken cancellationToken
    );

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
