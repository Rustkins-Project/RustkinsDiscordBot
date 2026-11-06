using Microsoft.Extensions.Options;
using NetCord.Gateway;
using NetCord.Hosting.Gateway;
using RustkinsDiscordBot.Api;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Api.Questions;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostDiscordServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotDiscord(this IServiceCollection services)
    {
        services
            .AddOptions<DiscordOptions>()
            .BindConfiguration(DiscordOptions.SectionName)
            .Validate(
                options =>
                    !string.IsNullOrWhiteSpace(options.BotToken)
                    && options.GuildId > 0
                    && options.Channels.PullRequests > 0
                    && options.Channels.AgentQuestions > 0
                    && options.Channels.CiAlerts > 0
                    && options.Channels.Infrastructure > 0
                    && options.Channels.Activities > 0,
                "Discord bot token, guild, pull request, question, CI, infrastructure and activity channels are required."
            )
            .ValidateOnStart();

        services.AddHostedService<QuestionCommandRegistrar>();
        services.AddSingleton<IDiscordRestClient, NetCordDiscordRestClient>();
        services.AddSingleton<DiscordMessageReconciler>();
        services.AddGatewayHandler<AnswerInteractionHandler>();
        services.AddDiscordGateway(
            (options, services) =>
            {
                var discord = services.GetRequiredService<IOptions<DiscordOptions>>().Value;
                options.Token = discord.BotToken;
                options.Intents = GatewayIntents.Guilds;
                options.AutoStartStop = discord.EnableGateway;
            }
        );

        return services;
    }
}
