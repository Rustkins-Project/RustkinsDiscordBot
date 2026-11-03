using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class AgentQuestionRow
{
    public Guid Id { get; set; }
    public Guid IdempotencyKey { get; set; }
    public string RequestedBy { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string Title { get; set; } = "";
    public string Question { get; set; } = "";
    public string Context { get; set; } = "";
    public string ReferencesJson { get; set; } = "[]";
    public string Status { get; set; } = QuestionStatus.Pending.ToValue();
    public DateTimeOffset CreatedAt { get; set; }
    public long? GuildId { get; set; }
    public long? ChannelId { get; set; }
    public long? MessageId { get; set; }
    public long? ThreadId { get; set; }
    public string PublicationState { get; set; } = QuestionPublicationStatus.Pending.ToValue();
    public int PublicationAttempts { get; set; }
    public DateTimeOffset NextPublicationAttemptAt { get; set; }
    public string? PublicationError { get; set; }
    public string AnswerNoticeState { get; set; } = QuestionAnswerNoticeState.None.ToValue();
    public int AnswerNoticeAttempts { get; set; }
    public DateTimeOffset NextAnswerNoticeAttemptAt { get; set; }
    public string? AnswerNoticeError { get; set; }
}
