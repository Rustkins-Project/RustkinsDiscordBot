using RustkinsDiscordBot.Application.Extensions;
using RustkinsDiscordBot.Infrastructure.Extensions;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotServices(this IServiceCollection services)
    {
        services.AddRustkinsBotApplication();
        services.AddRustkinsBotInfrastructure();

        services.AddRustkinsBotSecurity();
        services.AddRustkinsBotQuestions();
        services.AddRustkinsBotWorkflows();
        services.AddRustkinsBotMonitoring();
        services.AddRustkinsBotRetention();
        services.AddRustkinsBotActivityDigest();
        services.AddRustkinsBotDiscord();
        services.AddRustkinsBotPullRequests();
        services.AddRustkinsBotHttp();

        return services;
    }
}
