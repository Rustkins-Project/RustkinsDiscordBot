namespace RustkinsDiscordBot.Domain.ContinuousIntegration;

public sealed record WorkflowRun(
    long RepositoryId,
    string Repository,
    long WorkflowId,
    string WorkflowName,
    string RefKey,
    string RefLabel,
    long RunId,
    int RunNumber,
    int Attempt,
    string Conclusion,
    string HeadSha,
    string Url
);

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

    public string? NotificationFor(WorkflowRun run) =>
        run.Conclusion switch
        {
            "failure" when Conclusion != "failure" => "failure",
            "success" when Conclusion == "failure" => "recovery",
            _ => null,
        };
}
