namespace RustkinsDiscordBot.Api.Extensions;

public static class HostBuilderExtensions
{
    public static WebApplicationBuilder ConfigureRustkinsBotHost(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole();

        return builder;
    }
}
