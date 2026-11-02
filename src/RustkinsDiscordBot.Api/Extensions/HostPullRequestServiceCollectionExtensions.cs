using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.PullRequests;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Infrastructure.GitHub;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostPullRequestServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotPullRequests(this IServiceCollection services)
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

        services
            .AddOptions<PullRequestOptions>()
            .BindConfiguration(PullRequestOptions.SectionName)
            .Validate(
                options =>
                    options.ReminderDelayHours > 0
                    && options.ReminderIntervalHours > 0
                    && options.MaxAutomaticReminders >= 0,
                "Pull request reminder settings are invalid."
            )
            .ValidateOnStart();

        services.AddScoped<IPullRequestStore, SqlitePullRequestStore>();
        services.AddScoped<PullRequestCoordinator>();
        services.AddScoped<IPullRequestMessages, DiscordPullRequestMessages>();
        services.AddHttpClient<GitHubApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.github.com/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RustkinsDiscordBot/1.0");
        });
        services.AddScoped<IPullRequestSource, GitHubPullRequestSource>();
        services.AddHostedService<PullRequestWorker>();

        return services;
    }
}
