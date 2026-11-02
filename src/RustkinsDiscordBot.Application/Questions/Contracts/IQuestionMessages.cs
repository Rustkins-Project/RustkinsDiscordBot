using RustkinsDiscordBot.Domain.Questions;

using RustkinsDiscordBot.Application.Questions.Models;

namespace RustkinsDiscordBot.Application.Questions.Contracts;

public interface IQuestionMessages
{
    Task<QuestionMessageLocation> PublishAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    );
    Task NotifyAnsweredAsync(TeamQuestion question, CancellationToken cancellationToken);
}
