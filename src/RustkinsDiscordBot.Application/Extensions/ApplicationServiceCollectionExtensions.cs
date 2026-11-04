using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Application.Team.Configuration;

namespace RustkinsDiscordBot.Application.Extensions;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddOptions<TeamOptions>().BindConfiguration(TeamOptions.SectionName);
        services.AddSingleton(provider => new TeamDirectory(
            provider
                .GetRequiredService<IOptions<TeamOptions>>()
                .Value.Users.Select(user => new TeamMemberInput(user.DiscordId, user.GitHubLogin))
        ));

        services.AddScoped<QuestionWorkflow>();
        services.AddScoped<ActivityDigestCoordinator>();
        services.AddScoped<WorkflowCoordinator>();
        services.AddScoped<MonitoringCoordinator>();
        services.AddScoped<PullRequestCoordinator>();

        return services;
    }
}
