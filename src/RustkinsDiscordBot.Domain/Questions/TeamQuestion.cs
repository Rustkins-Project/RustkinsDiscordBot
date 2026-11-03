namespace RustkinsDiscordBot.Domain.Questions;

public sealed record TeamQuestion(
    Guid Id,
    Guid IdempotencyKey,
    string RequestedBy,
    string RequestHash,
    string Title,
    string Question,
    string Context,
    IReadOnlyList<QuestionReference> References,
    QuestionStatus Status,
    DateTimeOffset CreatedAt,
    ulong? GuildId,
    ulong? ChannelId,
    ulong? MessageId,
    ulong? ThreadId,
    ValidatedAnswer? Answer,
    QuestionPublicationStatus PublicationStatus = QuestionPublicationStatus.Pending
)
{
    public string? ThreadUrl =>
        GuildId is ulong guild && ThreadId is ulong thread
            ? $"https://discord.com/channels/{guild}/{thread}"
            : null;
}
