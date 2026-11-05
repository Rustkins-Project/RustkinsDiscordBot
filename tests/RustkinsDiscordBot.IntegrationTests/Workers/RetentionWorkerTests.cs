using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Retention;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;
using RustkinsDiscordBot.Infrastructure.Retention;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class RetentionWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProcessAsync_ResolvesAScopedStoreAndPrunesAtCurrentTime()
    {
        await using var database = new SqliteTestDatabase("retention-worker");
        await database.MigrateAsync();
        await using (var db = database.CreateContext())
        {
            db.AuditEvents.AddRange(AuditEvent(Now.AddDays(-31)), AuditEvent(Now.AddDays(-29)));
            await db.SaveChangesAsync();
        }
        var services = new ServiceCollection();
        services.AddScoped<BotDbContext>(_ => database.CreateContext());
        services.AddScoped<SqliteRetentionStore>();
        await using var provider = services.BuildServiceProvider();
        var worker = new RetentionWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RetentionOptions { AuditDays = 30 }),
            NullLogger<RetentionWorker>.Instance,
            new FixedTimeProvider(Now)
        );

        await worker.ProcessAsync(default);

        await using var check = database.CreateContext();
        var remaining = Assert.Single(await check.AuditEvents.ToListAsync());
        Assert.Equal(Now.AddDays(-29), remaining.OccurredAt);
    }

    private static AuditEventRow AuditEvent(DateTimeOffset occurredAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            ActorDiscordId = 1,
            Action = "test",
            Outcome = "success",
            Reference = "worker",
            OccurredAt = occurredAt,
        };

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
