using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Infrastructure.Questions;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostQuestionServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotQuestions(this IServiceCollection services)
    {
        services.AddScoped<IQuestionStore, SqliteQuestionStore>();
        services.AddScoped<QuestionWorkflow>();
        services.AddScoped<IQuestionMessages, DiscordQuestionMessages>();
        services.AddHostedService<QuestionWorker>();

        return services;
    }
}
