namespace RustkinsDiscordBot.Domain.ContinuousIntegration;

public enum WorkflowNotificationKind
{
    Failure,
    Recovery,
}

public static class WorkflowNotificationKindValues
{
    public static string ToValue(this WorkflowNotificationKind kind) =>
        kind switch
        {
            WorkflowNotificationKind.Failure => "failure",
            WorkflowNotificationKind.Recovery => "recovery",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    public static WorkflowNotificationKind Parse(string value) =>
        value switch
        {
            "failure" => WorkflowNotificationKind.Failure,
            "recovery" => WorkflowNotificationKind.Recovery,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown workflow notification kind."
            ),
        };
}
