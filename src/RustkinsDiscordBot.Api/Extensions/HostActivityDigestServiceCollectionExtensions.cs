using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Infrastructure.Activities;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostActivityDigestServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotActivityDigest(this IServiceCollection services)
    {
        services
            .AddOptions<ActivityDigestOptions>()
            .BindConfiguration(ActivityDigestOptions.SectionName)
            .Validate(
                options =>
                    IsRepository(options.Repository)
                    && !string.IsNullOrWhiteSpace(options.Branch)
                    && options.Hour is >= 0 and <= 23
                    && options.Minute is >= 0 and <= 59
                    && options.RecentHours is > 0 and <= 168
                    && options.RetryMinutes is > 0 and <= 60
                    && IsTimeZone(options.TimeZoneId),
                "Activity digest configuration is invalid."
            )
            .ValidateOnStart();
        services
            .AddOptions<ActivitySummaryOptions>()
            .BindConfiguration(ActivitySummaryOptions.SectionName)
            .Validate(
                options =>
                    options.MaxInputCharacters is >= 2_000 and <= 100_000
                    && (
                        !options.Enabled
                        || (
                            options.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase)
                            && IsHttpAddress(options.Ollama.BaseAddress)
                            && !string.IsNullOrWhiteSpace(options.Ollama.Model)
                            && OllamaModelVerifier.IsValidDigest(options.Ollama.ExpectedDigest)
                            && options.Ollama.TimeoutSeconds is >= 1 and <= 600
                            && options.Ollama.MaxOutputTokens is >= 100 and <= 2_000
                        )
                    ),
                "Activity summary configuration is invalid."
            )
            .ValidateOnStart();
        services.AddScoped<IActivityDigestMessages, DiscordActivityDigestMessages>();
        services.AddScoped<IActivitySummaryMessages, DiscordActivitySummaryMessages>();
        services.AddSingleton<DisabledActivityDigestSummarizer>();
        services.AddHttpClient<OllamaActivityDigestSummarizer>(
            (provider, client) =>
            {
                var configuration = provider
                    .GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivitySummaryOptions>>()
                    .Value.Ollama;
                var address = configuration.BaseAddress.EndsWith('/')
                    ? configuration.BaseAddress
                    : configuration.BaseAddress + "/";
                client.BaseAddress = new Uri(address);
                client.Timeout = TimeSpan.FromSeconds(configuration.TimeoutSeconds);
            }
        );
        services.AddScoped<IActivityDigestSummarizer>(provider =>
        {
            var configuration = provider
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivitySummaryOptions>>()
                .Value;
            return configuration.Enabled
                ? provider.GetRequiredService<OllamaActivityDigestSummarizer>()
                : provider.GetRequiredService<DisabledActivityDigestSummarizer>();
        });
        services.AddHostedService<ActivityDigestWorker>();
        return services;
    }

    private static bool IsRepository(string repository)
    {
        var parts = repository.Split('/');
        return parts.Length == 2
            && parts.All(part =>
                part.Length > 0
                && part.All(character =>
                    char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'
                )
            );
    }

    private static bool IsTimeZone(string id)
    {
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    private static bool IsHttpAddress(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
}
