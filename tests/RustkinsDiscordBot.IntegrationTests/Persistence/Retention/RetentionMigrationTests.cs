using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class RetentionMigrationTests
{
    [Fact]
    public async Task Migration_ConvertsExistingRetentionTimestampWithoutChangingItsInstant()
    {
        await using var database = new SqliteTestDatabase("retention-migration");
        await using var db = database.Context();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261105161059_D7ActivityDigestOperations");
        var expected = new DateTimeOffset(2026, 10, 1, 12, 34, 56, 789, TimeSpan.FromHours(2));
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "AuditEvents"
                ("Id", "ActorDiscordId", "Action", "Outcome", "Reference", "OccurredAt")
            VALUES ({0}, 0, 'migration', 'test', 'retention', {1});
            """,
            Guid.NewGuid(),
            expected.ToString("O", CultureInfo.InvariantCulture)
        );

        await migrator.MigrateAsync();
        db.ChangeTracker.Clear();

        var migrated = await db.AuditEvents.SingleAsync();
        Assert.Equal(expected.ToUniversalTime(), migrated.OccurredAt);
    }
}
