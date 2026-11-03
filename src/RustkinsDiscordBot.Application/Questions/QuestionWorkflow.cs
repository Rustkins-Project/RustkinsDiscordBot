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
    TeamDirectory team,
    TimeProvider timeProvider
)
{
    public async Task<TeamQuestion> AskAsync(
        string requestedBy,
        AskQuestion input,
        CancellationToken cancellationToken
    )
    {
        Validate(input);
        var now = timeProvider.GetUtcNow();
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
            QuestionStatus.Pending,
            now,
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
        var now = timeProvider.GetUtcNow();
        if (!team.CanValidateAnswer(selection.ValidatedByDiscordId))
        {
            await store.RecordRejectedValidationAsync(selection, cancellationToken);
            return false;
        }
        var question = await store.FindByThreadAsync(selection.ThreadId, cancellationToken);
        if (
            question is null
            || question.GuildId != selection.GuildId
            || question.Status != QuestionStatus.Pending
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
            now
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
        Dictionary<string, string[]> errors = [];
        if (input.IdempotencyKey == Guid.Empty)
            errors["idempotency_key"] = ["A non-empty idempotency key is required."];
        AddTextError(errors, "title", input.Title, 150);
        AddTextError(errors, "question", input.Question, 4000);
        AddTextError(errors, "context", input.Context, 2000);
        if (input.References is null)
            errors["references"] = ["References are required."];
        else if (input.References.Count > 10)
            errors["references"] = ["At most 10 references are allowed."];
        else
        {
            for (var index = 0; index < input.References.Count; index++)
            {
                var reference = input.References[index];
                if (reference is null)
                {
                    errors[$"references[{index}]"] = ["A reference is required."];
                    continue;
                }
                AddTextError(errors, $"references[{index}].label", reference.Label, 100);
                if (
                    string.IsNullOrWhiteSpace(reference.Url)
                    || reference.Url.Length > 500
                    || !Uri.TryCreate(reference.Url, UriKind.Absolute, out var url)
                    || url.Scheme != Uri.UriSchemeHttps
                )
                    errors[$"references[{index}].url"] =
                    [
                        "An absolute HTTPS URL of at most 500 characters is required.",
                    ];
            }
        }

        if (errors.Count > 0)
            throw new QuestionValidationException(errors);
    }

    private static void AddTextError(
        IDictionary<string, string[]> errors,
        string field,
        string value,
        int maximumLength
    )
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength)
            errors[field] =
            [
                $"A non-empty value of at most {maximumLength} characters is required.",
            ];
    }
}
