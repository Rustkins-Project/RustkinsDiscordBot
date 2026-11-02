using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration;

public sealed record PendingWorkflowDelivery(Guid Id, WorkflowRun Run);
