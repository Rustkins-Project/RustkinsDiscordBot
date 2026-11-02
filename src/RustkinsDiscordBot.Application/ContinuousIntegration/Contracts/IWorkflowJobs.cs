using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;

public interface IWorkflowJobs
{
    Task<IReadOnlyList<string>> GetFailedJobsAsync(
        WorkflowRun run,
        CancellationToken cancellationToken
    );
}
