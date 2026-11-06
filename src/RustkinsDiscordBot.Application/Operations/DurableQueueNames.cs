namespace RustkinsDiscordBot.Application.Operations;

public static class DurableQueueNames
{
    public const string PullRequestDeliveries = "pull-request-deliveries";
    public const string PullRequestReminders = "pull-request-reminders";
    public const string QuestionPublications = "question-publications";
    public const string QuestionAnswerNotices = "question-answer-notices";
    public const string WorkflowDeliveries = "workflow-deliveries";
    public const string WorkflowNotifications = "workflow-notifications";
    public const string InfrastructureNotifications = "infrastructure-notifications";
    public const string ActivityDigestPublications = "activity-digest-publications";
    public const string ActivitySummaryPublications = "activity-summary-publications";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        PullRequestDeliveries,
        PullRequestReminders,
        QuestionPublications,
        QuestionAnswerNotices,
        WorkflowDeliveries,
        WorkflowNotifications,
        InfrastructureNotifications,
        ActivityDigestPublications,
        ActivitySummaryPublications,
    };
}
