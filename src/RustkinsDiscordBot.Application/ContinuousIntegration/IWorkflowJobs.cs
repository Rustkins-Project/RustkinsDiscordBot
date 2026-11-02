using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Application.ContinuousIntegration;

public interface IWorkflowJobs
{
    Task<IReadOnlyList<string>> GetFailedJobsAsync(
        WorkflowRun run,
        CancellationToken cancellationToken
    );
}
