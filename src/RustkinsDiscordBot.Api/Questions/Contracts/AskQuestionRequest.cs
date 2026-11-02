using System.Text.Json.Serialization;

namespace RustkinsDiscordBot.Api.Questions.Contracts;

public sealed record AskQuestionRequest(
    [property: JsonPropertyName("idempotency_key")] Guid IdempotencyKey,
    string Title,
    string Question,
    string Context,
    IReadOnlyList<QuestionReferenceRequest> References
);
