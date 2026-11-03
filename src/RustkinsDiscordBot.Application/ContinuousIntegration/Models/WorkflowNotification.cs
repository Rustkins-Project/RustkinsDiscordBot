using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration.Models;

public sealed record WorkflowNotification(
    Guid Id,
    WorkflowRun Run,
    string Kind,
    IReadOnlyList<string> FailedJobs,
    DateTimeOffset CreatedAt = default
);
