using Microsoft.Extensions.DependencyInjection;

namespace RustkinsDiscordBot.Infrastructure.Extensions;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotInfrastructure(this IServiceCollection services)
    {
        services.AddRustkinsBotPersistence();
        services.AddRustkinsBotGitHub();

        return services;
    }
}
