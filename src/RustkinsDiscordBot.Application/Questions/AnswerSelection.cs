namespace RustkinsDiscordBot.Application.Questions;

public sealed record AnswerSelection(
    ulong GuildId,
    ulong ThreadId,
    ulong MessageId,
    string Content,
    ulong AnsweredByDiscordId,
    ulong ValidatedByDiscordId
);
