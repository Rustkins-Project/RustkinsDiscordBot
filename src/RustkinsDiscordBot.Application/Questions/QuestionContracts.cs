using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Application.Questions;

public sealed record AskQuestion(
    Guid IdempotencyKey,
    string Title,
    string Question,
    string Context,
    IReadOnlyList<QuestionReference> References
);

public sealed record AnswerSelection(
    ulong GuildId,
    ulong ThreadId,
    ulong MessageId,
    string Content,
    ulong AnsweredByDiscordId,
    ulong ValidatedByDiscordId
);

public sealed record QuestionMessageLocation(
    ulong GuildId,
    ulong ChannelId,
    ulong MessageId,
    ulong ThreadId
);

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
    Task FailPublicationAsync(
        Guid id,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken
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
    Task MarkAnswerNotifiedAsync(Guid id, CancellationToken cancellationToken);
    Task FailAnswerNoticeAsync(
        Guid id,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken
    );
}

public interface IQuestionMessages
{
    Task<QuestionMessageLocation> PublishAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    );
    Task NotifyAnsweredAsync(TeamQuestion question, CancellationToken cancellationToken);
}

public sealed class QuestionConflictException(string message) : Exception(message);
