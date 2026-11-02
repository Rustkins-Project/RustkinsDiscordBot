using Microsoft.Extensions.Logging;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Domain.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure.GitHub;

using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;

namespace RustkinsDiscordBot.Infrastructure.ContinuousIntegration;

public sealed class GitHubWorkflowJobs(GitHubApiClient api, ILogger<GitHubWorkflowJobs> logger)
    : IWorkflowJobs
{
    public async Task<IReadOnlyList<string>> GetFailedJobsAsync(
        WorkflowRun run,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await ReadFailedJobsAsync(run, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "Failed job names unavailable for workflow run {RunId} attempt {Attempt}",
                run.RunId,
                run.Attempt
            );
            return [];
        }
    }

    private async Task<IReadOnlyList<string>> ReadFailedJobsAsync(
        WorkflowRun run,
        CancellationToken cancellationToken
    )
    {
        var path = GitHubApiClient.RepositoryPath(run.Repository);
        var jobs = new List<string>();
        for (var page = 1; page <= 20; page++)
        {
            using var response = await api.GetAsync(
                $"{path}/actions/runs/{run.RunId}/attempts/{run.Attempt}/jobs?per_page=100&page={page}",
                cancellationToken
            );
            var root = response.RootElement;
            var pageJobs = root.GetProperty("jobs").EnumerateArray().ToArray();
            foreach (var job in pageJobs)
                if (job.GetProperty("conclusion").GetString() == "failure")
                    jobs.Add(job.GetProperty("name").GetString()!);
            if (pageJobs.Length < 100 || page * 100 >= root.GetProperty("total_count").GetInt32())
                return jobs;
        }
        throw new InvalidOperationException(
            "GitHub workflow job result exceeded the supported page limit."
        );
    }
}
