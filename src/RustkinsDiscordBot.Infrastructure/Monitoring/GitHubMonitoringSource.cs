using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Infrastructure.GitHub;

using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.Infrastructure.Monitoring;

public sealed class GitHubMonitoringSource(GitHubApiClient api) : IGitHubMonitoringSource
{
    public async Task<MonitoredRunner> GetRunnerAsync(
        string organization,
        long id,
        CancellationToken cancellationToken
    )
    {
        using var response = await api.GetAsync(
            $"orgs/{Uri.EscapeDataString(organization)}/actions/runners/{id}",
            cancellationToken
        );
        var root = response.RootElement;
        var status = root.GetProperty("status").GetString();
        if (status is not ("online" or "offline"))
            throw new InvalidOperationException("GitHub returned an unknown runner status.");
        return new MonitoredRunner(
            organization,
            id,
            root.GetProperty("name").GetString()!,
            status == "online"
        );
    }

    public async Task<IReadOnlyList<QueuedJob>> GetQueuedJobsAsync(
        string repository,
        CancellationToken cancellationToken
    )
    {
        var path = GitHubApiClient.RepositoryPath(repository);
        var runs = new HashSet<long>();
        foreach (var status in new[] { "queued", "in_progress" })
            for (var page = 1; page <= 10; page++)
            {
                using var response = await api.GetAsync(
                    $"{path}/actions/runs?status={status}&per_page=100&page={page}",
                    cancellationToken
                );
                var root = response.RootElement;
                var items = root.GetProperty("workflow_runs").EnumerateArray().ToArray();
                foreach (var run in items)
                    runs.Add(run.GetProperty("id").GetInt64());
                if (page * 100 >= root.GetProperty("total_count").GetInt32())
                    break;
                if (items.Length < 100 || page == 10)
                    throw new InvalidOperationException(
                        "GitHub workflow run result was incomplete."
                    );
            }
        var jobs = new List<QueuedJob>();
        foreach (var runId in runs)
            for (var page = 1; page <= 20; page++)
            {
                using var response = await api.GetAsync(
                    $"{path}/actions/runs/{runId}/jobs?filter=latest&per_page=100&page={page}",
                    cancellationToken
                );
                var root = response.RootElement;
                var items = root.GetProperty("jobs").EnumerateArray().ToArray();
                foreach (var job in items)
                    if (job.GetProperty("status").GetString() == "queued")
                        jobs.Add(
                            new QueuedJob(
                                job.GetProperty("id").GetInt64(),
                                repository,
                                job.GetProperty("name").GetString()!,
                                job.GetProperty("html_url").GetString()!
                            )
                        );
                if (page * 100 >= root.GetProperty("total_count").GetInt32())
                    break;
                if (items.Length < 100 || page == 20)
                    throw new InvalidOperationException(
                        "GitHub workflow job result was incomplete."
                    );
            }
        return jobs;
    }
}
