using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration;

public sealed record WorkflowNotification(
    Guid Id,
    WorkflowRun Run,
    string Kind,
    IReadOnlyList<string> FailedJobs
);
