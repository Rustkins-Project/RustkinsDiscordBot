using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace RustkinsDiscordBot.IntegrationTests;

internal sealed class TestHost : IDisposable
{
    public const string ServiceToken = "test-service-token-with-at-least-32-chars";

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"rustkins-bot-{Guid.NewGuid():N}.db"
    );

    public WebApplicationFactory<Program> Factory { get; }

    public TestHost(int maxQuestionsPerHour = 20)
    {
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration(
                (_, config) =>
                    config.AddInMemoryCollection(
                        TestConfiguration(
                            $"Data Source={_databasePath};Pooling=False",
                            maxQuestionsPerHour
                        )
                    )
            );
            builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
        });
    }

    public void Dispose()
    {
        Factory.Dispose();
        if (File.Exists(_databasePath))
            File.Delete(_databasePath);
    }

    private static IEnumerable<KeyValuePair<string, string?>> TestConfiguration(
        string connectionString,
        int maxQuestionsPerHour
    ) =>
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:BotDb"] = connectionString,
            ["Discord:BotToken"] =
                "MTIzNDU2Nzg5MDEyMzQ1Njc4.MTIzNDU2.abcdefghijklmnopqrstuvwxyz0123456789",
            ["Discord:EnableGateway"] = "false",
            ["InternalApi:ServiceToken"] = ServiceToken,
            ["InternalApi:Clients:0:GitHubLogin"] = "alice",
            ["InternalApi:Clients:0:Token"] = "test-ai-client-token-with-at-least-32-chars",
            ["InternalApi:Clients:1:GitHubLogin"] = "bob",
            ["InternalApi:Clients:1:Token"] = "test-bob-ai-client-token-with-at-least-32-chars",
            ["InternalApi:MaxQuestionsPerHour"] = maxQuestionsPerHour.ToString(),
            ["GitHub:AppId"] = "1",
            ["GitHub:InstallationId"] = "1",
            ["GitHub:PrivateKeyPath"] = "test.pem",
            ["GitHub:WebhookSecret"] = "test-webhook-secret",
            ["GitHub:AllowedRepositories:0"] = "Rustkins/bot",
            ["Discord:Channels:PullRequests"] = "123",
            ["Discord:Channels:AgentQuestions"] = "124",
            ["Discord:Channels:CiAlerts"] = "125",
            ["Discord:Channels:Infrastructure"] = "126",
            ["Discord:Channels:Activities"] = "127",
            ["Discord:GuildId"] = "456",
            ["Team:Users:0:DiscordId"] = "200",
            ["Team:Users:0:GitHubLogin"] = "alice",
            ["Team:Users:1:DiscordId"] = "201",
            ["Team:Users:1:GitHubLogin"] = "bob",
            ["Team:Users:2:DiscordId"] = "202",
            ["Team:Users:2:GitHubLogin"] = "charlie",
        };
}
