namespace RustkinsDiscordBot.Application.Monitoring.Models;

public enum InfrastructureNotificationKind
{
    RunnerOffline,
    RunnerOnline,
    JobQueued,
    JobResolved,
}

public static class InfrastructureNotificationKindValues
{
    public static string ToValue(this InfrastructureNotificationKind kind) =>
        kind switch
        {
            InfrastructureNotificationKind.RunnerOffline => "runner-offline",
            InfrastructureNotificationKind.RunnerOnline => "runner-online",
            InfrastructureNotificationKind.JobQueued => "job-queued",
            InfrastructureNotificationKind.JobResolved => "job-resolved",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    public static InfrastructureNotificationKind Parse(string value) =>
        value switch
        {
            "runner-offline" => InfrastructureNotificationKind.RunnerOffline,
            "runner-online" => InfrastructureNotificationKind.RunnerOnline,
            "job-queued" => InfrastructureNotificationKind.JobQueued,
            "job-resolved" => InfrastructureNotificationKind.JobResolved,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown infrastructure notification kind."
            ),
        };
}
