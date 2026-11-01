using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace RustkinsDiscordBot.Tests;

public sealed class FoundationTests
{
    private const string ServiceToken = "test-service-token-with-at-least-32-chars";

    [Fact]
    public void ConfigurationRejectsDuplicateTeamIdentities()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(TestConfiguration("Data Source=:memory:"))
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["Team:Users:2:GitHubLogin"] = "alice" }
            )
            .Build();

        Assert.Throws<InvalidOperationException>(() =>
            BotSettings.FromConfiguration(configuration)
        );
    }

    [Fact]
    public void ConfigurationUsesSpecifiedDefaultsAndRejectsInvalidThresholds()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(TestConfiguration("Data Source=:memory:"))
            .Build();
        var settings = BotSettings.FromConfiguration(config);
        Assert.Equal(48, settings.PullRequests.ReminderDelayHours);
        Assert.Equal(2, settings.PullRequests.MaxAutomaticReminders);
        Assert.Equal(0, settings.Retention.QuestionsDays);

        var invalid = new ConfigurationBuilder()
            .AddInMemoryCollection(TestConfiguration("Data Source=:memory:"))
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["Monitoring:RunnerPollMinutes"] = "0" }
            )
            .Build();
        Assert.Throws<InvalidOperationException>(() => BotSettings.FromConfiguration(invalid));
    }

    [Fact]
    public async Task InternalRouteRequiresTheServiceToken()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.GetAsync("/internal/status")).StatusCode
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "wrong-token"
        );
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.GetAsync("/internal/status")).StatusCode
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ServiceToken
        );
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/internal/status")).StatusCode);
    }

    [Fact]
    public async Task ReadinessRequiresAppliedMigrationAndDataSurvivesNewContext()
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
            db.AgentQuestions.Add(
                new AgentQuestion
                {
                    Id = Guid.NewGuid(),
                    RequestedBy = "alice",
                    IdempotencyKey = "key-1",
                    Title = "Decision",
                    Question = "Choose?",
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        using var secondScope = fixture.Factory.Services.CreateScope();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<BotDbContext>();
        Assert.Equal("Decision", (await secondDb.AgentQuestions.SingleAsync()).Title);
    }

    private static IEnumerable<KeyValuePair<string, string?>> TestConfiguration(
        string connectionString
    ) =>
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:BotDb"] = connectionString,
            ["Discord:BotToken"] =
                "MTIzNDU2Nzg5MDEyMzQ1Njc4.MTIzNDU2.abcdefghijklmnopqrstuvwxyz0123456789",
            ["Discord:GuildId"] = "100",
            ["Discord:EnableGateway"] = "false",
            ["Discord:Channels:PullRequests"] = "101",
            ["Discord:Channels:AgentQuestions"] = "102",
            ["Discord:Channels:CiAlerts"] = "103",
            ["Discord:Channels:Infrastructure"] = "104",
            ["InternalApi:ServiceToken"] = ServiceToken,
            ["Team:Users:0:DiscordId"] = "200",
            ["Team:Users:0:GitHubLogin"] = "alice",
            ["Team:Users:1:DiscordId"] = "201",
            ["Team:Users:1:GitHubLogin"] = "bob",
            ["Team:Users:2:DiscordId"] = "202",
            ["Team:Users:2:GitHubLogin"] = "charlie",
        };

    private sealed class TestHost : IDisposable
    {
        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-bot-{Guid.NewGuid():N}.db"
        );

        public WebApplicationFactory<Program> Factory { get; }

        public TestHost()
        {
            Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration(
                    (_, config) =>
                        config.AddInMemoryCollection(
                            TestConfiguration($"Data Source={_databasePath}")
                        )
                )
            );
        }

        public void Dispose()
        {
            Factory.Dispose();
            SqliteConnection.ClearAllPools();
            if (File.Exists(_databasePath))
                File.Delete(_databasePath);
        }
    }
}
