using Microsoft.Extensions.DependencyInjection;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Infrastructure.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure.GitHub;
using RustkinsDiscordBot.Infrastructure.Monitoring;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.Infrastructure.Extensions;

public static class InfrastructureGitHubServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotGitHub(this IServiceCollection services)
    {
        services
                    .AddOptions<GitHubOptions>()
                    .BindConfiguration(GitHubOptions.SectionName)
                    .Validate(
                        options =>
                            options.AppId > 0
                            && options.InstallationId > 0
                            && !string.IsNullOrWhiteSpace(options.PrivateKeyPath)
                            && !string.IsNullOrWhiteSpace(options.WebhookSecret)
                            && options.AllowedRepositories.Count > 0,
                        "GitHub App configuration is required."
                    )
                    .ValidateOnStart();

        services.AddHttpClient<GitHubApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.github.com/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RustkinsDiscordBot/1.0");
        });
        services.AddScoped<IPullRequestSource, GitHubPullRequestSource>();
        services.AddScoped<IGitHubMonitoringSource, GitHubMonitoringSource>();
        services.AddScoped<IWorkflowJobs, GitHubWorkflowJobs>();

        return services;
    }
}
