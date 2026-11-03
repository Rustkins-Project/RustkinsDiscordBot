using System.Text.Json.Serialization;

namespace RustkinsDiscordBot.Api.Questions.Contracts;

public sealed record QuestionResponse(
    [property: JsonPropertyName("question_id")] Guid QuestionId,
    string Status,
    [property: JsonPropertyName("publication_status")] string PublicationStatus,
    [property: JsonPropertyName("discord_thread_url")] string? DiscordThreadUrl,
    AnswerResponse? Answer
);
