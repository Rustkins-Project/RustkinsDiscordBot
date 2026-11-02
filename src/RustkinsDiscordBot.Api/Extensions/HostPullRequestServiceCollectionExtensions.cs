using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostPullRequestServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotPullRequests(this IServiceCollection services)
    {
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

        services.AddScoped<IPullRequestMessages, DiscordPullRequestMessages>();
        services.AddHostedService<PullRequestWorker>();

        return services;
    }
}
