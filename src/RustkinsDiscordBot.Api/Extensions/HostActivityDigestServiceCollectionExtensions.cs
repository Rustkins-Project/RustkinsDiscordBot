using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;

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
        services.AddScoped<IActivityDigestMessages, DiscordActivityDigestMessages>();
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
}
