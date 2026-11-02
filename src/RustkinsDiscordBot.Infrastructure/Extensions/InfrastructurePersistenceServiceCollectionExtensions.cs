using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Infrastructure.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure.Monitoring;
using RustkinsDiscordBot.Infrastructure.PullRequests;
using RustkinsDiscordBot.Infrastructure.Questions;
using RustkinsDiscordBot.Infrastructure.Retention;

namespace RustkinsDiscordBot.Infrastructure.Extensions;

public static class InfrastructurePersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotPersistence(this IServiceCollection services)
    {
        services
                    .AddOptions<DatabaseOptions>()
                    .BindConfiguration("ConnectionStrings")
                    .Validate(
                        options => !string.IsNullOrWhiteSpace(options.BotDb),
                        "ConnectionStrings:BotDb is required."
                    )
                    .ValidateOnStart();
        
                services.AddDbContext<BotDbContext>(
                    (services, options) =>
                        options.UseSqlite(
                            services.GetRequiredService<IOptions<DatabaseOptions>>().Value.BotDb
                        )
                );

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

        services.AddScoped<IPullRequestStore, SqlitePullRequestStore>();
        services.AddScoped<IQuestionStore, SqliteQuestionStore>();
        services.AddScoped<IWorkflowStore, SqliteWorkflowStore>();
        services.AddScoped<IInfrastructureStore, SqliteInfrastructureStore>();
        services.AddScoped<SqliteRetentionStore>();

        return services;
    }
}
