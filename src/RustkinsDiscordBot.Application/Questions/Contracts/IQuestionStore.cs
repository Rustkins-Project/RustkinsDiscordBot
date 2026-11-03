using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Application.Questions.Contracts;

public interface IQuestionStore
{
    Task<TeamQuestion> CreateOrFindAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    );
    Task<TeamQuestion?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<TeamQuestion?> FindByThreadAsync(ulong threadId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TeamQuestion>> GetDuePublicationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task MarkPublishedAsync(
        Guid id,
        QuestionMessageLocation location,
        CancellationToken cancellationToken
    );
    Task<bool> FailPublicationAsync(
        Guid id,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    );
    Task<bool> TryAnswerAsync(Guid id, ValidatedAnswer answer, CancellationToken cancellationToken);
    Task RecordRejectedValidationAsync(
        AnswerSelection selection,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<TeamQuestion>> GetDueAnswerNoticesAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task MarkAnswerNotifiedAsync(
        Guid id,
        QuestionMessageLocation location,
        CancellationToken cancellationToken
    );
    Task<bool> FailAnswerNoticeAsync(
        Guid id,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    );
}
