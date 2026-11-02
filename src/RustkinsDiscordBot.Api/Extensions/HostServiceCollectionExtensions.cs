namespace RustkinsDiscordBot.Api.Extensions;

public static class HostServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddRustkinsBotInfrastructure(configuration);
        services.AddRustkinsBotSecurity();
        services.AddRustkinsBotTeam();
        services.AddRustkinsBotQuestions();
        services.AddRustkinsBotWorkflows();
        services.AddRustkinsBotMonitoring();
        services.AddRustkinsBotRetention();
        services.AddRustkinsBotDiscord();
        services.AddRustkinsBotPullRequests();
        services.AddRustkinsBotHttp();

        return services;
    }
}
