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
        using var context = new WorkerTestContext(coordinator);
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

    private sealed class Source : IProjectActivitySource
    {
        public Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProjectActivity>>([
                new ProjectActivity("1", "alice", "Work", "feature", "in_progress", Now),
            ]);
    }

    private sealed class Messages : IActivityDigestMessages
    {
        public Task SendAsync(ActivityDigest digest, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class SummaryMessages : IActivitySummaryMessages
    {
        public Task SendAsync(
            ActivityDigest digest,
            ActivityDailySummary summary,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }

    private sealed class Store : IActivityDigestStore
    {
        public StoredActivityDigest? Value { get; private set; }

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
