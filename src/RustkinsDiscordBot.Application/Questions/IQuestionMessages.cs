using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Application.Questions;

public interface IQuestionMessages
{
    Task<QuestionMessageLocation> PublishAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    );
    Task NotifyAnsweredAsync(TeamQuestion question, CancellationToken cancellationToken);
}
