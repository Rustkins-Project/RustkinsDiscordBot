namespace RustkinsDiscordBot.Infrastructure.Retention;

public sealed class RetentionOptions
{
    public const string SectionName = "Retention";
    public int ClosedPrDays { get; set; } = 90;
    public int WebhookDeliveryDays { get; set; } = 7;
    public int NotificationHistoryDays { get; set; } = 30;
    public int AuditDays { get; set; } = 90;
    public int QuestionsDays { get; set; }
}
