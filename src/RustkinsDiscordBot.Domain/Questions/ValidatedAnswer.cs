namespace RustkinsDiscordBot.Domain.Questions;

public sealed record ValidatedAnswer(
    ulong MessageId,
    string Content,
    ulong AnsweredByDiscordId,
    ulong ValidatedByDiscordId,
    DateTimeOffset ValidatedAt
);
