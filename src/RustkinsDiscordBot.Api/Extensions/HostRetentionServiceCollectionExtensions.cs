using RustkinsDiscordBot.Api.Retention;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostRetentionServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotRetention(this IServiceCollection services)
    {
        services.AddHostedService<RetentionWorker>();

        return services;
    }
}
