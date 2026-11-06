using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.UnitTests;

public sealed class ActivityDigestCoordinatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Coordinator_KeepsActiveAndRecentlyFinishedActivities()
    {
        var source = new Activities([
            Activity("active", "Alexis", "in_progress", Now.AddDays(-10)),
            Activity("recent", "Timothy", "completed", Now.AddHours(-2)),
            Activity("old", "Loick", "completed", Now.AddDays(-2)),
        ]);
        var store = new Store();
        var messages = new Messages();

        await Coordinator(source, store, messages)
            .PublishDigestAsync(
                new DateOnly(2026, 11, 4),
                Now,
                Now.AddHours(-8),
                TimeSpan.FromHours(24),
                default
            );

        Assert.Collection(
            messages.Digest!.Activities,
            activity => Assert.Equal("active", activity.Id),
            activity => Assert.Equal("recent", activity.Id)
        );
        Assert.True(store.Value?.Published);
    }

    [Fact]
    public async Task Coordinator_UsesTheSameNineToNineWindowForUpdatedActivities()
    {
        var now = new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
        var windowStart = new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);
        var markerSince = new DateTimeOffset(2026, 11, 4, 23, 0, 0, TimeSpan.Zero);
        var source = new Activities([
            Activity("before-start", "Alexis", "completed", windowStart.AddMinutes(-1)),
            Activity("at-start", "Alexis", "completed", windowStart),
            Activity("before-end", "Loick", "completed", now.AddMinutes(-1)),
            Activity("at-end", "Loick", "completed", now),
            Activity("active", "Timothy", "in_progress", windowStart.AddDays(-3)),
        ]);
        var store = new Store();

        await Coordinator(source, store, new Messages())
            .PublishDigestAsync(
                new DateOnly(2026, 11, 5),
                now,
                markerSince,
                TimeSpan.FromHours(24),
                default,
                windowStart,
                now
            );

        Assert.Equal(windowStart, store.Value?.Digest.RecentSince);
        Assert.Equal(now, store.Value?.Digest.RecentUntil);
        Assert.Equal(3, store.Value?.Digest.Profiles?.Count);
        Assert.Equal(
            new[] { "at-start", "before-end", "active" },
            store.Value?.Digest.Activities.Select(activity => activity.Id)
        );
    }

    [Fact]
    public async Task Coordinator_RetriesThePersistedSnapshotAndSkipsPublishedDigest()
    {
        var source = new Activities([Activity("original", "Alexis", "in_progress", Now)]);
        var store = new Store();
        var messages = new Messages { FailuresRemaining = 1 };
        var coordinator = Coordinator(source, store, messages);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coordinator.PublishDigestAsync(
                new DateOnly(2026, 11, 4),
                Now,
                Now.AddHours(-8),
                TimeSpan.FromHours(24),
                default
            )
        );
        source.Values = [Activity("changed", "Timothy", "completed", Now)];
        await coordinator.PublishDigestAsync(
            new DateOnly(2026, 11, 4),
            Now.AddHours(1),
            Now.AddHours(-8),
            TimeSpan.FromHours(24),
            default
        );

        Assert.Equal(1, source.Calls);
        Assert.All(
            messages.Digests,
            digest => Assert.Equal("original", Assert.Single(digest.Activities).Id)
        );
        var afterRestartSource = new Activities(source.Values);
        var afterRestartMessages = new Messages();
        await Coordinator(afterRestartSource, store, afterRestartMessages)
            .PublishDigestAsync(
                new DateOnly(2026, 11, 4),
                Now.AddHours(2),
                Now.AddHours(-8),
                TimeSpan.FromHours(24),
                default
            );
        Assert.Equal(0, afterRestartSource.Calls);
        Assert.Empty(afterRestartMessages.Digests);
    }

    [Fact]
    public async Task Coordinator_PersistsGeneratedSummaryBeforeRetryingItsPublication()
    {
        var source = new Activities([Activity("active", "Alexis", "in_progress", Now)]);
        var store = new Store();
        var summarizer = new Summarizer();
        var summaryMessages = new SummaryMessages { FailuresRemaining = 1 };
        var coordinator = Coordinator(source, store, new Messages(), summarizer, summaryMessages);

        var reportDate = new DateOnly(2026, 11, 4);
        await coordinator.PublishDigestAsync(
            reportDate,
            Now,
            Now.AddHours(-8),
            TimeSpan.FromHours(24),
            default
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coordinator.PublishSummaryAsync(reportDate, default)
        );
        Assert.True(store.Value?.Published);
        Assert.NotNull(store.Value?.Summary);
        Assert.False(store.Value?.SummaryPublished);

        await coordinator.PublishSummaryAsync(reportDate, default);

        Assert.Equal(1, summarizer.Calls);
        Assert.Equal(2, summaryMessages.Summaries.Count);
        Assert.True(store.Value?.SummaryPublished);
    }

    private static ActivityDigestCoordinator Coordinator(
        IProjectActivitySource source,
        IActivityDigestStore store,
        IActivityDigestMessages messages,
        IActivityDigestSummarizer? summarizer = null,
        IActivitySummaryMessages? summaryMessages = null
    ) =>
        new(
            source,
            store,
            messages,
            summarizer ?? new DisabledActivityDigestSummarizer(),
            summaryMessages ?? new SummaryMessages()
        );

    private static ProjectActivity Activity(
        string id,
        string profile,
        string status,
        DateTimeOffset updatedAt,
        string? title = null,
        string type = "feature"
    ) =>
        new(
            id,
            profile,
            title ?? id,
            ActivityTypeValues.Parse(type),
            ActivityStatusValues.Parse(status),
            updatedAt
        );

    private sealed class Activities(IReadOnlyList<ProjectActivity> values) : IProjectActivitySource
    {
        public IReadOnlyList<ProjectActivity> Values { get; set; } = values;
        public int Calls { get; private set; }

        public Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Read());

        private IReadOnlyList<ProjectActivity> Read()
        {
            Calls++;
            return Values;
        }
    }

    private sealed class Messages : IActivityDigestMessages
    {
        public List<ActivityDigest> Digests { get; } = [];
        public ActivityDigest? Digest => Digests.LastOrDefault();
        public int FailuresRemaining { get; set; }

        public Task SendAsync(ActivityDigest digest, CancellationToken cancellationToken)
        {
            Digests.Add(digest);
            if (FailuresRemaining-- > 0)
                throw new InvalidOperationException("Discord unavailable");
            return Task.CompletedTask;
        }
    }

    private sealed class Store : IActivityDigestStore
    {
        public StoredActivityDigest? Value { get; private set; }

        public Task<IReadOnlyList<ActivityDigestWorkItem>> GetDueStagesAsync(
            DateOnly currentReportDate,
            bool scheduleCurrentPublication,
            DateTimeOffset now,
            bool summaryEnabled,
            CancellationToken cancellationToken
        ) => Task.FromResult<IReadOnlyList<ActivityDigestWorkItem>>([]);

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
        ) => Task.FromResult(false);

        public Task<StoredActivityDigest?> GetAsync(
            DateOnly reportDate,
            CancellationToken cancellationToken
        ) => Task.FromResult(Value?.Digest.ReportDate == reportDate ? Value : null);

        public Task<StoredActivityDigest> CreateAsync(
            ActivityDigest digest,
            CancellationToken cancellationToken
        )
        {
            Value ??= new StoredActivityDigest(digest, false, null, false);
            return Task.FromResult(Value);
        }

        public Task MarkPublishedAsync(DateOnly reportDate, CancellationToken cancellationToken)
        {
            if (Value?.Digest.ReportDate == reportDate)
                Value = Value with { Published = true };
            return Task.CompletedTask;
        }

        public Task<ActivityDailySummary> SaveSummaryAsync(
            DateOnly reportDate,
            ActivityDailySummary summary,
            CancellationToken cancellationToken
        )
        {
            if (Value?.Digest.ReportDate != reportDate)
                throw new InvalidOperationException();
            Value = Value with { Summary = Value.Summary ?? summary };
            return Task.FromResult(Value.Summary);
        }

        public Task MarkSummaryPublishedAsync(
            DateOnly reportDate,
            CancellationToken cancellationToken
        )
        {
            if (Value?.Digest.ReportDate == reportDate)
                Value = Value with { SummaryPublished = true };
            return Task.CompletedTask;
        }
    }

    private sealed class Summarizer : IActivityDigestSummarizer
    {
        public bool Enabled => true;
        public int Calls { get; private set; }

        public Task<ActivityDailySummary> SummarizeAsync(
            ActivityDigest digest,
            CancellationToken cancellationToken
        )
        {
            Calls++;
            return Task.FromResult(
                new ActivityDailySummary(
                    digest.ReportDate.AddDays(-1),
                    "Résumé",
                    [new ActivityMemberSummary("Alexis", "", "Travail en cours", "", "")]
                )
            );
        }
    }

    private sealed class SummaryMessages : IActivitySummaryMessages
    {
        public List<ActivityDailySummary> Summaries { get; } = [];
        public int FailuresRemaining { get; set; }

        public Task SendAsync(
            ActivityDigest digest,
            ActivityDailySummary summary,
            CancellationToken cancellationToken
        )
        {
            Summaries.Add(summary);
            if (FailuresRemaining-- > 0)
                throw new InvalidOperationException("Discord unavailable");
            return Task.CompletedTask;
        }
    }
}
