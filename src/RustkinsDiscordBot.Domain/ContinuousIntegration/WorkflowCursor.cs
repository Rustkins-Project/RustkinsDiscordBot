namespace RustkinsDiscordBot.Domain.ContinuousIntegration;

public sealed record WorkflowCursor(int RunNumber, int Attempt, string? Conclusion)
{
    public bool HasSeen(WorkflowRun run) =>
        RunNumber > run.RunNumber || (RunNumber == run.RunNumber && Attempt >= run.Attempt);

    public string? NextConclusion(WorkflowRun run) =>
        run.Conclusion switch
        {
            "failure" => "failure",
            "success" => "success",
            _ => Conclusion,
        };

    public WorkflowNotificationKind? NotificationFor(WorkflowRun run) =>
        run.Conclusion switch
        {
            "failure" when Conclusion != "failure" => WorkflowNotificationKind.Failure,
            "success" when Conclusion == "failure" => WorkflowNotificationKind.Recovery,
            _ => null,
        };
}
