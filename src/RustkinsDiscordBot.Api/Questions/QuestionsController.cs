using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RustkinsDiscordBot.Api.Questions.Contracts;
using RustkinsDiscordBot.Api.Security;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Models;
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
        if (request.References is null || request.References.Any(reference => reference is null))
            throw new QuestionValidationException(
                new Dictionary<string, string[]>
                {
                    ["references"] = ["References must not contain null values."],
                }
            );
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
        return Ok(ToResponse(question ?? throw new QuestionNotFoundException()));
    }

    private static QuestionResponse ToResponse(TeamQuestion question) =>
        new(
            question.Id,
            question.Status.ToValue(),
            question.PublicationStatus.ToValue(),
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
