using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Application.Questions;

public sealed class QuestionWorkflow(
    IQuestionStore store,
    IQuestionMessages messages,
    TeamDirectory team
)
{
    public async Task<TeamQuestion> AskAsync(
        string requestedBy,
        AskQuestion input,
        CancellationToken cancellationToken
    )
    {
        Validate(input);
        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input)))
        );
        var question = new TeamQuestion(
            Guid.NewGuid(),
            input.IdempotencyKey,
            requestedBy,
            hash,
            input.Title.Trim(),
            input.Question.Trim(),
            input.Context.Trim(),
            input.References,
            "pending",
            DateTimeOffset.UtcNow,
            null,
            null,
            null,
            null,
            null
        );
        var stored = await store.CreateOrFindAsync(question, cancellationToken);
        if (!string.Equals(stored.RequestHash, hash, StringComparison.Ordinal))
            throw new QuestionConflictException(
                "Idempotency key already used with different content."
            );
        return stored;
    }

    public async Task<TeamQuestion?> GetAsync(
        Guid id,
        string requestedBy,
        CancellationToken cancellationToken
    )
    {
        var question = await store.FindAsync(id, cancellationToken);
        return
            question is not null
            && string.Equals(question.RequestedBy, requestedBy, StringComparison.OrdinalIgnoreCase)
            ? question
            : null;
    }

    public async Task PublishAsync(TeamQuestion question, CancellationToken cancellationToken)
    {
        var location = await messages.PublishAsync(question, cancellationToken);
        await store.MarkPublishedAsync(question.Id, location, cancellationToken);
    }

    public async Task<bool> AnswerAsync(
        AnswerSelection selection,
        CancellationToken cancellationToken
    )
    {
        if (!team.CanValidateAnswer(selection.ValidatedByDiscordId))
        {
            await store.RecordRejectedValidationAsync(selection, cancellationToken);
            return false;
        }
        var question = await store.FindByThreadAsync(selection.ThreadId, cancellationToken);
        if (
            question is null
            || question.GuildId != selection.GuildId
            || question.Status != "pending"
            || selection.MessageId == 0
            || selection.AnsweredByDiscordId == 0
            || string.IsNullOrWhiteSpace(selection.Content)
        )
        {
            await store.RecordRejectedValidationAsync(selection, cancellationToken);
            return false;
        }
        var answer = new ValidatedAnswer(
            selection.MessageId,
            selection.Content,
            selection.AnsweredByDiscordId,
            selection.ValidatedByDiscordId,
            DateTimeOffset.UtcNow
        );
        var accepted = await store.TryAnswerAsync(question.Id, answer, cancellationToken);
        if (!accepted)
            await store.RecordRejectedValidationAsync(selection, cancellationToken);
        return accepted;
    }

    public async Task NotifyAnsweredAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    )
    {
        var location = await messages.NotifyAnsweredAsync(question, cancellationToken);
        await store.MarkAnswerNotifiedAsync(question.Id, location, cancellationToken);
    }

    private static void Validate(AskQuestion input)
    {
        if (
            input.IdempotencyKey == Guid.Empty
            || string.IsNullOrWhiteSpace(input.Title)
            || input.Title.Length > 150
            || string.IsNullOrWhiteSpace(input.Question)
            || input.Question.Length > 4000
            || string.IsNullOrWhiteSpace(input.Context)
            || input.Context.Length > 2000
            || input.References is null
            || input.References.Count > 10
            || input.References.Any(reference =>
                reference is null
                || string.IsNullOrWhiteSpace(reference.Label)
                || reference.Label.Length > 100
                || reference.Url is null
                || reference.Url.Length > 500
                || !Uri.TryCreate(reference.Url, UriKind.Absolute, out var url)
                || url.Scheme != Uri.UriSchemeHttps
            )
        )
            throw new ArgumentException("Invalid question input.", nameof(input));
    }
}
