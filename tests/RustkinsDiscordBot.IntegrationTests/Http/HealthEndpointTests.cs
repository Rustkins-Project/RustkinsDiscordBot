using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RustkinsDiscordBot.Infrastructure;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class HealthEndpointTests
{
    [Fact]
    public async Task Readiness_MigrationNotApplied_ReturnsUnavailableThenReady()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(
            HttpStatusCode.ServiceUnavailable,
            (await client.GetAsync("/health/ready")).StatusCode
        );

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BotDbContext>();
            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        using var secondScope = fixture.Factory.Services.CreateScope();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<BotDbContext>();
        Assert.Equal(11, (await secondDb.Database.GetAppliedMigrationsAsync()).Count());
    }
}
