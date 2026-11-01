using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Application;
using RustkinsDiscordBot.Infrastructure;

namespace RustkinsDiscordBot.Tests;

public sealed class FoundationTests
{
    private const string ServiceToken = "test-service-token-with-at-least-32-chars";

    [Fact]
    public void TeamDirectory_DuplicateLogin_RejectsConfiguration()
    {
        Assert.Throws<ArgumentException>(() =>
            new TeamDirectory([
                new TeamMemberInput(200, "alice"),
                new TeamMemberInput(201, "bob"),
                new TeamMemberInput(202, "ALICE"),
            ])
        );
    }

    [Fact]
    public void TeamDirectory_ConfiguredMember_MapsLoginAndAllowsValidation()
    {
        var directory = new TeamDirectory([
            new TeamMemberInput(200, "alice"),
            new TeamMemberInput(201, "bob"),
            new TeamMemberInput(202, "charlie"),
        ]);

        Assert.Equal(3, directory.Count);
        Assert.Equal((ulong)200, directory.FindDiscordId("ALICE"));
        Assert.True(directory.CanValidateAnswer(201));
        Assert.False(directory.CanValidateAnswer(999));
    }

    [Fact]
    public async Task InternalStatus_InvalidCredentials_ReturnsUnauthorizedProblem()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();

        foreach (var token in new string?[] { null, "wrong-token" })
        {
            client.DefaultRequestHeaders.Authorization = token is null
                ? null
                : new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.GetAsync("/internal/status");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
            var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
            Assert.Equal("unauthenticated", problem?.ErrorCode);
        }
    }

    [Fact]
    public async Task InternalStatus_ValidCredentials_ReturnsConfiguredTeamCount()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ServiceToken
        );

        using var response = await client.GetAsync("/internal/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var status = await response.Content.ReadFromJsonAsync<InternalStatusResponse>();
        Assert.Equal("available", status?.Status);
        Assert.Equal(3, status?.TeamMembersConfigured);
    }

    [Fact]
    public async Task OpenApi_DevelopmentDocument_DescribesInternalStatus()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(
            document.RootElement.GetProperty("paths").TryGetProperty("/internal/status", out _)
        );
    }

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
        Assert.Single(await secondDb.Database.GetAppliedMigrationsAsync());
    }

    private static IEnumerable<KeyValuePair<string, string?>> TestConfiguration(
        string connectionString
    ) =>
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:BotDb"] = connectionString,
            ["Discord:BotToken"] =
                "MTIzNDU2Nzg5MDEyMzQ1Njc4.MTIzNDU2.abcdefghijklmnopqrstuvwxyz0123456789",
            ["Discord:EnableGateway"] = "false",
            ["InternalApi:ServiceToken"] = ServiceToken,
            ["Team:Users:0:DiscordId"] = "200",
            ["Team:Users:0:GitHubLogin"] = "alice",
            ["Team:Users:1:DiscordId"] = "201",
            ["Team:Users:1:GitHubLogin"] = "bob",
            ["Team:Users:2:DiscordId"] = "202",
            ["Team:Users:2:GitHubLogin"] = "charlie",
        };

    private sealed record ProblemResponse(string ErrorCode);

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
            {
                builder.ConfigureAppConfiguration(
                    (_, config) =>
                        config.AddInMemoryCollection(
                            TestConfiguration($"Data Source={_databasePath}")
                        )
                );
                builder.ConfigureTestServices(services =>
                {
                    var gateway = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType?.FullName
                            == "NetCord.Hosting.Gateway.GatewayClientHostedService"
                    );
                    services.Remove(gateway);
                });
            });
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
