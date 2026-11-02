using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostQuestionServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotQuestions(this IServiceCollection services)
    {
        services.AddScoped<IQuestionMessages, DiscordQuestionMessages>();
        services.AddHostedService<QuestionWorker>();

        return services;
    }
}
