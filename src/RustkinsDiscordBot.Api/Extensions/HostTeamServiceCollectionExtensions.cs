using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostTeamServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotTeam(this IServiceCollection services)
    {
        services.AddOptions<TeamOptions>().BindConfiguration(TeamOptions.SectionName);
        services.AddSingleton(services => new TeamDirectory(
            services
                .GetRequiredService<IOptions<TeamOptions>>()
                .Value.Users.Select(user => new TeamMemberInput(user.DiscordId, user.GitHubLogin))
        ));

        return services;
    }
}
