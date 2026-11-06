using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.Infrastructure.Activities;

public sealed class SqliteActivityDigestStore(BotDbContext db, TimeProvider? timeProvider = null)
    : IActivityDigestStore
{
    private const string Pending = "pending";
    private const string Failed = "failed";
    private const string Completed = "completed";
    private const string None = "none";
    private const int MaximumPublicationAttempts = 5;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<IReadOnlyList<ActivityDigestWorkItem>> GetDueStagesAsync(
        DateOnly currentReportDate,
        bool scheduleCurrentPublication,
        DateTimeOffset now,
        bool summaryEnabled,
        CancellationToken cancellationToken
    )
    {
        var currentKey = Key(currentReportDate);
        var rows = await db
            .ActivityDigests.AsNoTracking()
            .Where(row =>
                row.ReportDate.CompareTo(currentKey) <= 0
                && (
                    row.PublishedAt == null
                        && row.PublicationState != Failed
                        && (
                            row.PublicationNextAttemptAt == null
                            || row.PublicationNextAttemptAt <= now
                        )
                    || summaryEnabled
                        && row.PublishedAt != null
                        && row.SummaryPublishedAt == null
                        && row.SummaryState != Failed
                        && (
                            row.SummaryState == None
                            || row.SummaryNextAttemptAt == null
                            || row.SummaryNextAttemptAt <= now
                        )
                )
            )
            .OrderBy(row => row.ReportDate)
            .Select(row => new { row.ReportDate, row.PublishedAt })
            .ToListAsync(cancellationToken);
        var work = rows.Select(row => new ActivityDigestWorkItem(
                DateOnly.ParseExact(row.ReportDate, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.PublishedAt is null
                    ? ActivityDigestStage.Publication
                    : ActivityDigestStage.Summary
            ))
            .ToList();
        if (
            scheduleCurrentPublication
            && !await db.ActivityDigests.AnyAsync(
                row => row.ReportDate == currentKey,
                cancellationToken
            )
        )
            work.Add(
                new ActivityDigestWorkItem(currentReportDate, ActivityDigestStage.Publication)
            );
        return work;
    }

    public async Task StartAttemptAsync(
        DateOnly reportDate,
        ActivityDigestStage stage,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var key = Key(reportDate);
        var row = await db.ActivityDigests.FindAsync([key], cancellationToken);
        if (row is null)
        {
            if (stage != ActivityDigestStage.Publication)
                throw new InvalidOperationException($"Activity digest '{key}' does not exist.");
            row = new ActivityDigestRow
            {
                ReportDate = key,
                PayloadJson = "",
                CreatedAt = now,
                PublicationNextAttemptAt = now,
            };
            db.ActivityDigests.Add(row);
        }
        if (stage == ActivityDigestStage.Publication)
        {
            row.PublicationState = Pending;
            row.PublicationLastAttemptedAt = now;
        }
        else
        {
            if (row.PublishedAt is null)
                throw new InvalidOperationException($"Activity digest '{key}' is not published.");
            row.SummaryState = Pending;
            row.SummaryLastAttemptedAt = now;
            row.SummaryNextAttemptAt ??= now;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailAttemptAsync(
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
        var key = Key(reportDate);
        var row = await db.ActivityDigests.FindAsync([key], cancellationToken);
        if (row is null)
            throw new InvalidOperationException($"Activity digest '{key}' does not exist.");
        var nextAttempt = now.Add(retryDelay);
        if (retryNotBefore > nextAttempt)
            nextAttempt = retryNotBefore.Value;
        bool deadLetter;
        if (stage == ActivityDigestStage.Publication)
        {
            row.PublicationAttempts++;
            deadLetter = !retryable || row.PublicationAttempts >= MaximumPublicationAttempts;
            row.PublicationState = deadLetter ? Failed : Pending;
            row.PublicationNextAttemptAt = deadLetter ? null : nextAttempt;
            row.PublicationError = error;
        }
        else
        {
            row.SummaryAttempts++;
            deadLetter = !retryable;
            row.SummaryState = deadLetter ? Failed : Pending;
            row.SummaryNextAttemptAt = deadLetter ? null : nextAttempt;
            row.SummaryError = error;
        }
        await db.SaveChangesAsync(cancellationToken);
        return deadLetter;
    }

    public async Task<StoredActivityDigest?> GetAsync(
        DateOnly reportDate,
        CancellationToken cancellationToken
    )
    {
        var row = await db
            .ActivityDigests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ReportDate == Key(reportDate), cancellationToken);
        return row is null || string.IsNullOrEmpty(row.PayloadJson) ? null : ToStored(row);
    }

    public async Task<StoredActivityDigest> CreateAsync(
        ActivityDigest digest,
        CancellationToken cancellationToken
    )
    {
        var key = Key(digest.ReportDate);
        var existing = await db.ActivityDigests.FindAsync([key], cancellationToken);
        if (existing is not null && !string.IsNullOrEmpty(existing.PayloadJson))
            return ToStored(existing);
        var now = _timeProvider.GetUtcNow();
        if (existing is null)
        {
            existing = new ActivityDigestRow
            {
                ReportDate = key,
                CreatedAt = now,
                PublicationNextAttemptAt = now,
            };
            db.ActivityDigests.Add(existing);
        }
        existing.PayloadJson = JsonSerializer.Serialize(digest);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            var concurrent = await db
                .ActivityDigests.AsNoTracking()
                .SingleOrDefaultAsync(item => item.ReportDate == key, cancellationToken);
            if (concurrent is not null && !string.IsNullOrEmpty(concurrent.PayloadJson))
                return ToStored(concurrent);
            throw;
        }
        return new StoredActivityDigest(digest, false, null, false);
    }

    public async Task MarkPublishedAsync(DateOnly reportDate, CancellationToken cancellationToken)
    {
        var row = await db.ActivityDigests.FindAsync([Key(reportDate)], cancellationToken);
        if (row is null || row.PublishedAt is not null)
            return;
        row.PublishedAt = _timeProvider.GetUtcNow();
        row.PublicationState = Completed;
        row.PublicationNextAttemptAt = null;
        row.PublicationError = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<ActivityDailySummary> SaveSummaryAsync(
        DateOnly reportDate,
        ActivityDailySummary summary,
        CancellationToken cancellationToken
    )
    {
        var row = await db.ActivityDigests.FindAsync([Key(reportDate)], cancellationToken);
        if (row is null)
            throw new InvalidOperationException(
                $"Activity digest '{Key(reportDate)}' does not exist."
            );
        if (row.SummaryJson is not null)
            return DeserializeSummary(row);
        row.SummaryJson = JsonSerializer.Serialize(summary);
        await db.SaveChangesAsync(cancellationToken);
        return summary;
    }

    public async Task MarkSummaryPublishedAsync(
        DateOnly reportDate,
        CancellationToken cancellationToken
    )
    {
        var row = await db.ActivityDigests.FindAsync([Key(reportDate)], cancellationToken);
        if (row is null || row.SummaryPublishedAt is not null)
            return;
        if (row.SummaryJson is null)
            throw new InvalidOperationException(
                $"Activity digest '{Key(reportDate)}' has no generated summary."
            );
        row.SummaryPublishedAt = _timeProvider.GetUtcNow();
        row.SummaryState = Completed;
        row.SummaryNextAttemptAt = null;
        row.SummaryError = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static StoredActivityDigest ToStored(ActivityDigestRow row)
    {
        var digest =
            JsonSerializer.Deserialize<ActivityDigest>(row.PayloadJson)
            ?? throw new InvalidOperationException(
                $"Stored activity digest '{row.ReportDate}' is invalid."
            );
        var summary = row.SummaryJson is null ? null : DeserializeSummary(row);
        return new StoredActivityDigest(
            digest,
            row.PublishedAt is not null,
            summary,
            row.SummaryPublishedAt is not null
        );
    }

    private static ActivityDailySummary DeserializeSummary(ActivityDigestRow row) =>
        JsonSerializer.Deserialize<ActivityDailySummary>(row.SummaryJson!)
        ?? throw new InvalidOperationException(
            $"Stored activity summary '{row.ReportDate}' is invalid."
        );

    private static string Key(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
