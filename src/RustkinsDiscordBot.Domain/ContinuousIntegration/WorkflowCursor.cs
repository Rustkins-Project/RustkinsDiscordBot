namespace RustkinsDiscordBot.Domain.ContinuousIntegration;

public sealed record WorkflowCursor(int RunNumber, int Attempt, WorkflowConclusion? Conclusion)
{
    public bool HasSeen(WorkflowRun run) =>
        RunNumber > run.RunNumber || (RunNumber == run.RunNumber && Attempt >= run.Attempt);

    public WorkflowConclusion? NextConclusion(WorkflowRun run) =>
        run.Conclusion switch
        {
            WorkflowConclusion.Failure => WorkflowConclusion.Failure,
            WorkflowConclusion.Success => WorkflowConclusion.Success,
            _ => Conclusion,
        };

    public WorkflowNotificationKind? NotificationFor(WorkflowRun run) =>
        run.Conclusion switch
        {
            WorkflowConclusion.Failure when Conclusion != WorkflowConclusion.Failure =>
                WorkflowNotificationKind.Failure,
            WorkflowConclusion.Success when Conclusion == WorkflowConclusion.Failure =>
                WorkflowNotificationKind.Recovery,
            _ => null,
        };
}
