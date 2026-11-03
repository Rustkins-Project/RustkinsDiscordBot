using Microsoft.Extensions.DependencyInjection;

namespace RustkinsDiscordBot.Application.Extensions;

public static class ApplicationStartupExtensions
{
    public static void ValidateRustkinsBotApplication(this IServiceProvider services)
    {
        _ = services.GetRequiredService<TeamDirectory>();
    }
}
