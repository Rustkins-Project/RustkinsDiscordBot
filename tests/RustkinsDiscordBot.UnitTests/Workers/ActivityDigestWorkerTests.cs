using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.UnitTests;

public sealed class ActivityDigestWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(24, 8)]
    [InlineData(6, 2)]
    public async Task ProcessAsync_PublishesTheConfiguredLocalWindow(
        int recentHours,
        int startUtcHour
    )
    {
        var store = new Store();
        var coordinator = new ActivityDigestCoordinator(
            new Source(),
            store,
            new Messages(),
            new DisabledActivityDigestSummarizer(),
            new SummaryMessages()
        );
        using var context = new WorkerTestContext(coordinator, store);
        var worker = new ActivityDigestWorker(
            context.Scopes,
            Options.Create(
                new ActivityDigestOptions
                {
                    TimeZoneId = "Europe/Paris",
                    Hour = 9,
                    RecentHours = recentHours,
                }
            ),
            TestLogger<ActivityDigestWorker>.Instance,
            new FixedTimeProvider(Now)
        );

        await worker.ProcessAsync(default);

        var digest = Assert.IsType<ActivityDigest>(store.Value?.Digest);
        Assert.Equal(new DateOnly(2026, 11, 5), digest.ReportDate);
        Assert.Equal(
            new DateTimeOffset(
                2026,
                11,
                recentHours == 24 ? 4 : 5,
                startUtcHour,
                0,
                0,
                TimeSpan.Zero
            ),
            digest.RecentSince
        );
        Assert.Equal(Now, digest.RecentUntil);
        Assert.True(store.Value?.Published);
    }

    [Fact]
    public async Task ProcessAsync_PersistsTheClassifiedFailureForTheDueStage()
    {
        var store = new Store();
        var coordinator = new ActivityDigestCoordinator(
            new FailingSource(),
            store,
            new Messages(),
            new DisabledActivityDigestSummarizer(),
            new SummaryMessages()
        );
        using var context = new WorkerTestContext(coordinator, store);
        var worker = new ActivityDigestWorker(
            context.Scopes,
            Options.Create(new ActivityDigestOptions { TimeZoneId = "Europe/Paris", Hour = 9 }),
            TestLogger<ActivityDigestWorker>.Instance,
            new FixedTimeProvider(Now)
        );

        await worker.ProcessAsync(default);

        Assert.Equal(ActivityDigestStage.Publication, store.FailedStage);
        Assert.Equal("invalid_operation", store.LastError);
        Assert.False(store.LastFailureRetryable);
    }

    [Fact]
    public async Task ProcessAsync_PublishesHistoricalRequeuedWorkBeforeTodaysSchedule()
    {
        var historicalDate = new DateOnly(2026, 11, 4);
        var digest = new ActivityDigest(
            historicalDate,
            Now.AddDays(-2),
            Now.AddDays(-2),
            [
                new ProjectActivity(
                    "1",
                    "alice",
                    "Work",
                    ActivityType.Feature,
                    ActivityStatus.InProgress,
                    Now
                ),
            ]
        );
        var store = new Store(new StoredActivityDigest(digest, false, null, false));
        var messages = new Messages();
        var coordinator = new ActivityDigestCoordinator(
            new FailingSource(),
            store,
            messages,
            new DisabledActivityDigestSummarizer(),
            new SummaryMessages()
        );
        using var context = new WorkerTestContext(coordinator, store);
        var worker = new ActivityDigestWorker(
            context.Scopes,
            Options.Create(new ActivityDigestOptions { TimeZoneId = "Europe/Paris", Hour = 23 }),
            TestLogger<ActivityDigestWorker>.Instance,
            new FixedTimeProvider(Now)
        );

        await worker.ProcessAsync(default);

        Assert.True(store.Value?.Published);
        Assert.Equal(historicalDate, Assert.Single(messages.ReportDates));
    }

    private sealed class Source : IProjectActivitySource
    {
        public Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProjectActivity>>([
                new ProjectActivity(
                    "1",
                    "alice",
                    "Work",
                    ActivityType.Feature,
                    ActivityStatus.InProgress,
                    Now
                ),
            ]);
    }

    private sealed class FailingSource : IProjectActivitySource
    {
        public Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Invalid activity frontmatter");
    }

    private sealed class Messages : IActivityDigestMessages
    {
        public List<DateOnly> ReportDates { get; } = [];

        public Task SendAsync(ActivityDigest digest, CancellationToken cancellationToken)
        {
            ReportDates.Add(digest.ReportDate);
            return Task.CompletedTask;
        }
    }

    private sealed class SummaryMessages : IActivitySummaryMessages
    {
        public Task SendAsync(
            ActivityDigest digest,
            ActivityDailySummary summary,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }

    private sealed class Store(StoredActivityDigest? value = null) : IActivityDigestStore
    {
        private bool _hasFailed;
        public StoredActivityDigest? Value { get; private set; } = value;
        public ActivityDigestStage? FailedStage { get; private set; }
        public string? LastError { get; private set; }
        public bool? LastFailureRetryable { get; private set; }

        public Task<IReadOnlyList<ActivityDigestWorkItem>> GetDueStagesAsync(
            DateOnly currentReportDate,
            bool scheduleCurrentPublication,
            DateTimeOffset now,
            bool summaryEnabled,
            CancellationToken cancellationToken
        )
        {
            if (_hasFailed)
                return Task.FromResult<IReadOnlyList<ActivityDigestWorkItem>>([]);
            if (Value is null)
                return Task.FromResult<IReadOnlyList<ActivityDigestWorkItem>>(
                    scheduleCurrentPublication
                        ?
                        [
                            new ActivityDigestWorkItem(
                                currentReportDate,
                                ActivityDigestStage.Publication
                            ),
                        ]
                        : []
                );
            if (!Value.Published)
                return Task.FromResult<IReadOnlyList<ActivityDigestWorkItem>>([
                    new ActivityDigestWorkItem(
                        Value.Digest.ReportDate,
                        ActivityDigestStage.Publication
                    ),
                ]);
            return Task.FromResult<IReadOnlyList<ActivityDigestWorkItem>>(
                summaryEnabled && !Value.SummaryPublished
                    ?
                    [
                        new ActivityDigestWorkItem(
                            Value.Digest.ReportDate,
                            ActivityDigestStage.Summary
                        ),
                    ]
                    : []
            );
        }

        public Task StartAttemptAsync(
            DateOnly reportDate,
            ActivityDigestStage stage,
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;

        public Task<bool> FailAttemptAsync(
            DateOnly reportDate,
            ActivityDigestStage stage,
            DateTimeOffset now,
            TimeSpan retryDelay,
            string error,
            bool retryable,
            DateTimeOffset? retryNotBefore,
            CancellationToken cancellationToken
        )
        {
            _hasFailed = true;
            FailedStage = stage;
            LastError = error;
            LastFailureRetryable = retryable;
            return Task.FromResult(!retryable);
        }

        public Task<StoredActivityDigest?> GetAsync(
            DateOnly reportDate,
            CancellationToken cancellationToken
        ) => Task.FromResult(Value);

        public Task<StoredActivityDigest> CreateAsync(
            ActivityDigest digest,
            CancellationToken cancellationToken
        )
        {
            Value = new StoredActivityDigest(digest, false, null, false);
            return Task.FromResult(Value);
        }

        public Task MarkPublishedAsync(DateOnly reportDate, CancellationToken cancellationToken)
        {
            Value = Value! with { Published = true };
            return Task.CompletedTask;
        }

        public Task<ActivityDailySummary> SaveSummaryAsync(
            DateOnly reportDate,
            ActivityDailySummary summary,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task MarkSummaryPublishedAsync(
            DateOnly reportDate,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }
}
