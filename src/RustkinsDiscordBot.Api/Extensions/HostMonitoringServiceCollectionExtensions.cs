using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Monitoring;
using RustkinsDiscordBot.Application.Monitoring.Contracts;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostMonitoringServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotMonitoring(this IServiceCollection services)
    {
        services
                    .AddOptions<MonitoringOptions>()
                    .BindConfiguration(MonitoringOptions.SectionName)
                    .Validate(
                        options =>
                            options.RunnerPollMinutes > 0
                            && options.RunnerOfflineConsecutiveChecks > 0
                            && options.QueuedJobThresholdMinutes > 0
                            && options.Runners.All(runner =>
                                runner.Id > 0
                                && !string.IsNullOrWhiteSpace(runner.Organization)
                                && runner.Organization.All(character =>
                                    char.IsAsciiLetterOrDigit(character) || character == '-'
                                )
                            )
                            && options
                                .Runners.Select(runner =>
                                    $"{runner.Organization.ToUpperInvariant()}:{runner.Id}"
                                )
                                .Distinct(StringComparer.Ordinal)
                                .Count() == options.Runners.Count,
                        "GitHub monitoring configuration is invalid."
                    )
                    .ValidateOnStart();

        services.AddScoped<IInfrastructureMessages, DiscordInfrastructureMessages>();
        services.AddHostedService<MonitoringWorker>();

        return services;
    }
}
