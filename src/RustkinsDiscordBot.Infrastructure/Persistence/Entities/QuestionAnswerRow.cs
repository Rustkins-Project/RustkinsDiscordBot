namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class QuestionAnswerRow
{
    public Guid QuestionId { get; set; }
    public long MessageId { get; set; }
    public string Content { get; set; } = "";
    public long AnsweredByDiscordId { get; set; }
    public long ValidatedByDiscordId { get; set; }
    public DateTimeOffset ValidatedAt { get; set; }
}
