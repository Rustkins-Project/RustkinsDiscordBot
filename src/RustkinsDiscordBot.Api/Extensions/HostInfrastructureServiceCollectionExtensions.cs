using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Infrastructure;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services
            .AddOptions<DatabaseOptions>()
            .BindConfiguration("ConnectionStrings")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.BotDb),
                "ConnectionStrings:BotDb is required."
            )
            .ValidateOnStart();

        services.AddDbContext<BotDbContext>(
            (services, options) =>
                options.UseSqlite(
                    services.GetRequiredService<IOptions<DatabaseOptions>>().Value.BotDb
                )
        );

        return services;
    }
}
