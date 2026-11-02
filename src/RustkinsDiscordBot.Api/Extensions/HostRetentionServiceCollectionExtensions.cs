using RustkinsDiscordBot.Api.Retention;
using RustkinsDiscordBot.Infrastructure.Retention;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostRetentionServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotRetention(this IServiceCollection services)
    {
        services
            .AddOptions<RetentionOptions>()
            .BindConfiguration(RetentionOptions.SectionName)
            .Validate(
                options =>
                    options.ClosedPrDays > 0
                    && options.WebhookDeliveryDays > 0
                    && options.NotificationHistoryDays > 0
                    && options.AuditDays > 0
                    && options.QuestionsDays >= 0,
                "Retention periods are invalid."
            )
            .ValidateOnStart();

        services.AddScoped<SqliteRetentionStore>();
        services.AddHostedService<RetentionWorker>();

        return services;
    }
}
