using System.Text.Json.Serialization;

namespace RustkinsDiscordBot.Api.Questions.Contracts;

public sealed record AnswerResponse(
    string Content,
    [property: JsonPropertyName("discord_message_url")] string DiscordMessageUrl,
    [property: JsonPropertyName("answered_by_discord_id")] string AnsweredByDiscordId,
    [property: JsonPropertyName("validated_by_discord_id")] string ValidatedByDiscordId,
    [property: JsonPropertyName("validated_at")] DateTimeOffset ValidatedAt
);
