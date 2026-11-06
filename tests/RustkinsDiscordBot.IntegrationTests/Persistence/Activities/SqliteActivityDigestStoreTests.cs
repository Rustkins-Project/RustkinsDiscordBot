using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Activities;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class SqliteActivityDigestStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SqliteStore_PersistsTheExactSnapshotAndPublicationState()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new BotDbContext(
            new DbContextOptionsBuilder<BotDbContext>().UseSqlite(connection).Options
        );
        await db.Database.MigrateAsync();
        var store = new SqliteActivityDigestStore(db);
        var digest = new ActivityDigest(
            new DateOnly(2026, 11, 4),
            Now.AddHours(-24),
            Now.AddHours(-8),
            [Activity("persisted", "Alexis", "in_progress", Now)]
        );

        await store.CreateAsync(digest, default);
        var pending = await store.GetAsync(digest.ReportDate, default);
        await store.MarkPublishedAsync(digest.ReportDate, default);
        var summary = new ActivityDailySummary(
            digest.ReportDate.AddDays(-1),
            "Vue d'ensemble",
            [new ActivityMemberSummary("Alexis", "Livré", "", "", "")]
        );
        await store.SaveSummaryAsync(digest.ReportDate, summary, default);
        await store.MarkSummaryPublishedAsync(digest.ReportDate, default);
        var published = await store.GetAsync(digest.ReportDate, default);

        Assert.False(pending?.Published);
        Assert.Equal(digest.ReportDate, pending?.Digest.ReportDate);
        Assert.Equal(digest.RecentSince, pending?.Digest.RecentSince);
        Assert.Equal(digest.MarkerSince, pending?.Digest.MarkerSince);
        Assert.Equal("persisted", Assert.Single(pending!.Digest.Activities).Id);
        Assert.True(published?.Published);
        Assert.Equal("persisted", Assert.Single(published!.Digest.Activities).Id);
        Assert.True(published.SummaryPublished);
        Assert.Equal("Vue d'ensemble", published.Summary?.Overview);
    }

    [Fact]
    public async Task SqliteStore_PersistsRetryScheduleAndKeepsTransientSummaryFailuresPending()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new BotDbContext(
            new DbContextOptionsBuilder<BotDbContext>().UseSqlite(connection).Options
        );
        await db.Database.MigrateAsync();
        var store = new SqliteActivityDigestStore(db, new FixedTimeProvider(Now));
        var reportDate = new DateOnly(2026, 11, 4);
        var retryDelay = TimeSpan.FromMinutes(15);

        await store.StartAttemptAsync(reportDate, ActivityDigestStage.Publication, Now, default);
        Assert.False(
            await store.FailAttemptAsync(
                reportDate,
                ActivityDigestStage.Publication,
                Now,
                retryDelay,
                "network_error",
                true,
                null,
                default
            )
        );
        Assert.Empty(
            await store.GetDueStagesAsync(reportDate, true, Now.AddMinutes(14), true, default)
        );
        Assert.Equal(
            new ActivityDigestWorkItem(reportDate, ActivityDigestStage.Publication),
            Assert.Single(
                await store.GetDueStagesAsync(reportDate, true, Now.AddMinutes(15), true, default)
            )
        );

        var digest = new ActivityDigest(
            reportDate,
            Now.AddHours(-24),
            Now.AddHours(-8),
            [Activity("persisted", "Alexis", "in_progress", Now)]
        );
        await store.CreateAsync(digest, default);
        await store.MarkPublishedAsync(reportDate, default);
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var attemptedAt = Now.AddHours(attempt + 1);
            await store.StartAttemptAsync(
                reportDate,
                ActivityDigestStage.Summary,
                attemptedAt,
                default
            );
            Assert.False(
                await store.FailAttemptAsync(
                    reportDate,
                    ActivityDigestStage.Summary,
                    attemptedAt,
                    retryDelay,
                    "network_error",
                    true,
                    null,
                    default
                )
            );
        }

        var row = await db.ActivityDigests.FindAsync("2026-11-04");
        Assert.Equal("pending", row?.SummaryState);
        Assert.Equal(6, row?.SummaryAttempts);
        Assert.Equal("network_error", row?.SummaryError);
        Assert.Equal(Now.AddHours(6).Add(retryDelay), row?.SummaryNextAttemptAt);
        Assert.Equal(
            new ActivityDigestWorkItem(reportDate, ActivityDigestStage.Summary),
            Assert.Single(
                await store.GetDueStagesAsync(
                    reportDate.AddDays(1),
                    false,
                    Now.AddDays(1),
                    true,
                    default
                )
            )
        );
    }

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

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
