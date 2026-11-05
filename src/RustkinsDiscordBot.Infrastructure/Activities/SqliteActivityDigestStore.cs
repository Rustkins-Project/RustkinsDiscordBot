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
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<StoredActivityDigest?> GetAsync(
        DateOnly reportDate,
        CancellationToken cancellationToken
    )
    {
        var key = Key(reportDate);
        var row = await db
            .ActivityDigests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ReportDate == key, cancellationToken);
        return row is null ? null : ToStored(row);
    }

    public async Task<StoredActivityDigest> CreateAsync(
        ActivityDigest digest,
        CancellationToken cancellationToken
    )
    {
        var key = Key(digest.ReportDate);
        var existing = await db.ActivityDigests.FindAsync([key], cancellationToken);
        if (existing is not null)
            return ToStored(existing);
        db.ActivityDigests.Add(
            new ActivityDigestRow
            {
                ReportDate = key,
                PayloadJson = JsonSerializer.Serialize(digest),
                CreatedAt = _timeProvider.GetUtcNow(),
            }
        );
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
            if (concurrent is not null)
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
