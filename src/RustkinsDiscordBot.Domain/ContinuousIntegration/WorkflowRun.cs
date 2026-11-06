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
    WorkflowConclusion Conclusion,
    string HeadSha,
    string Url
);
