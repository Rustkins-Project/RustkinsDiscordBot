using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.Reliability;
using RustkinsDiscordBot.Infrastructure.GitHub;
using RustkinsDiscordBot.Infrastructure.Monitoring;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class GitHubMonitoringSourceTests
{
    [Fact]
    public async Task Source_ReadsOnlyConfiguredRunnerAndQueuedJobsWithoutLogs()
    {
        var keyPath = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-monitoring-key-{Guid.NewGuid():N}.pem"
        );
        using var rsa = RSA.Create(2048);
        await File.WriteAllTextAsync(keyPath, rsa.ExportRSAPrivateKeyPem());
        try
        {
            using var handler = new MonitoringHandler();
            using var client = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.github.com/"),
            };
            var source = new GitHubMonitoringSource(
                new GitHubApiClient(
                    client,
                    new GitHubInstallationTokenProvider(
                        client,
                        Options.Create(
                            new GitHubOptions
                            {
                                AppId = 1,
                                InstallationId = 2,
                                PrivateKeyPath = keyPath,
                            }
                        )
                    )
                )
            );
            var runner = await source.GetRunnerAsync("Rustkins", 17, default);
            Assert.False(runner.Online);
            Assert.Equal("build-1", runner.Name);
            var jobs = await source.GetQueuedJobsAsync("Rustkins/bot", default);
            var job = Assert.Single(jobs);
            Assert.Equal("build", job.Name);
            Assert.Equal("https://github.com/Rustkins/bot/actions/runs/8/job/81", job.Url);
            Assert.DoesNotContain(
                handler.Paths,
                path => path.Contains("logs", StringComparison.Ordinal)
            );
            handler.IncompleteRuns = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                source.GetQueuedJobsAsync("Rustkins/bot", default)
            );
            handler.IncompleteRuns = false;
            handler.Fail = true;
            await Assert.ThrowsAsync<ExternalRequestException>(() =>
                source.GetQueuedJobsAsync("Rustkins/bot", default)
            );
        }
        finally
        {
            File.Delete(keyPath);
        }
    }

    private sealed class MonitoringHandler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public bool Fail { get; set; }
        public bool IncompleteRuns { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri!.PathAndQuery;
            Paths.Add(path);
            if (Fail && !path.Contains("access_tokens", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var json = path switch
            {
                var value when value.Contains("access_tokens", StringComparison.Ordinal) =>
                    "{\"token\":\"test-token\",\"expires_at\":\"2030-01-01T00:00:00Z\"}",
                "/orgs/Rustkins/actions/runners/17" =>
                    "{\"id\":17,\"name\":\"build-1\",\"status\":\"offline\"}",
                var value
                    when value.Contains("/actions/runs?status=queued", StringComparison.Ordinal) =>
                    IncompleteRuns
                        ? "{\"total_count\":101,\"workflow_runs\":[{\"id\":8}]}"
                        : "{\"total_count\":1,\"workflow_runs\":[{\"id\":8}]}",
                var value
                    when value.Contains(
                        "/actions/runs?status=in_progress",
                        StringComparison.Ordinal
                    ) => "{\"total_count\":0,\"workflow_runs\":[]}",
                var value when value.Contains("/actions/runs/8/jobs", StringComparison.Ordinal) =>
                    "{\"total_count\":2,\"jobs\":[{\"id\":81,\"name\":\"build\",\"status\":\"queued\",\"html_url\":\"https://github.com/Rustkins/bot/actions/runs/8/job/81\"},{\"id\":82,\"name\":\"test\",\"status\":\"in_progress\",\"html_url\":\"https://github.com/Rustkins/bot/actions/runs/8/job/82\"}]}",
                _ => throw new InvalidOperationException(path),
            };
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                }
            );
        }
    }
}
