using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Application.Questions.Contracts;

public interface IQuestionMessages
{
    Task<QuestionMessageLocation> PublishAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    );
    Task<QuestionMessageLocation> NotifyAnsweredAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    );
}
