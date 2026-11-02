using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration.Models;

public sealed record PendingWorkflowDelivery(Guid Id, WorkflowRun Run);
