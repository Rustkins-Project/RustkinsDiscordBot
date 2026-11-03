using Microsoft.Extensions.DependencyInjection;
using RustkinsDiscordBot.Application.Team;

namespace RustkinsDiscordBot.Application.Extensions;

public static class ApplicationStartupExtensions
{
    public static void ValidateRustkinsBotApplication(this IServiceProvider services)
    {
        _ = services.GetRequiredService<TeamDirectory>();
    }
}
