using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Api.Security;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Api.Questions;

[ApiController]
[Route("internal/questions")]
[Authorize(Policy = SecurityPolicies.AiClient)]
public sealed class QuestionsController(QuestionWorkflow workflow) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("QuestionCreation")]
    [RequestSizeLimit(16_384)]
    public async Task<ActionResult<QuestionResponse>> Ask(
        [FromBody] AskQuestionRequest request,
        CancellationToken cancellationToken
    )
    {
        try
        {
            if (
                request.References is null
                || request.References.Any(reference => reference is null)
            )
                throw new ArgumentException("Invalid references.", nameof(request));
            var question = await workflow.AskAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                new AskQuestion(
                    request.IdempotencyKey,
                    request.Title,
                    request.Question,
                    request.Context,
                    request
                        .References.Select(reference => new QuestionReference(
                            reference.Label,
                            reference.Url
                        ))
                        .ToArray()
                ),
                cancellationToken
            );
            return Accepted(ToResponse(question));
        }
        catch (ArgumentException)
        {
            return StatusCode(
                StatusCodes.Status422UnprocessableEntity,
                ApiProblem.Create(HttpContext, 422, "Invalid question", "invalid_question")
            );
        }
        catch (QuestionConflictException)
        {
            return Conflict(
                ApiProblem.Create(
                    HttpContext,
                    409,
                    "Idempotency key conflict",
                    "idempotency_conflict"
                )
            );
        }
    }

    [HttpGet("{questionId:guid}")]
    public async Task<ActionResult<QuestionResponse>> Get(
        Guid questionId,
        CancellationToken cancellationToken
    )
    {
        var question = await workflow.GetAsync(
            questionId,
            User.FindFirstValue(ClaimTypes.NameIdentifier)!,
            cancellationToken
        );
        return question is null
            ? NotFound(
                ApiProblem.Create(HttpContext, 404, "Question not found", "question_not_found")
            )
            : Ok(ToResponse(question));
    }

    private static QuestionResponse ToResponse(TeamQuestion question) =>
        new(
            question.Id,
            question.Status,
            question.ThreadUrl,
            question.Answer is null || question.ThreadId is null || question.GuildId is null
                ? null
                : new AnswerResponse(
                    question.Answer.Content,
                    $"https://discord.com/channels/{question.GuildId}/{question.ThreadId}/{question.Answer.MessageId}",
                    question.Answer.AnsweredByDiscordId.ToString(),
                    question.Answer.ValidatedByDiscordId.ToString(),
                    question.Answer.ValidatedAt
                )
        );
}

public sealed record QuestionReferenceRequest(string Label, string Url);

public sealed record AskQuestionRequest(
    [property: JsonPropertyName("idempotency_key")] Guid IdempotencyKey,
    string Title,
    string Question,
    string Context,
    IReadOnlyList<QuestionReferenceRequest> References
);

public sealed record QuestionResponse(
    [property: JsonPropertyName("question_id")] Guid QuestionId,
    string Status,
    [property: JsonPropertyName("discord_thread_url")] string? DiscordThreadUrl,
    AnswerResponse? Answer
);

public sealed record AnswerResponse(
    string Content,
    [property: JsonPropertyName("discord_message_url")] string DiscordMessageUrl,
    [property: JsonPropertyName("answered_by_discord_id")] string AnsweredByDiscordId,
    [property: JsonPropertyName("validated_by_discord_id")] string ValidatedByDiscordId,
    [property: JsonPropertyName("validated_at")] DateTimeOffset ValidatedAt
);
