using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Domain.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class GitHubWorkflowJobsTests
{
    [Fact]
    public async Task FailedJobs_UsesExactAttemptAndAllPagesWithoutLogs()
    {
        var keyPath = Path.Combine(Path.GetTempPath(), $"rustkins-ci-key-{Guid.NewGuid():N}.pem");
        using var rsa = RSA.Create(2048);
        await File.WriteAllTextAsync(keyPath, rsa.ExportRSAPrivateKeyPem());
        try
        {
            using var handler = new JobsHandler();
            using var client = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.github.com/"),
            };
            var source = new GitHubWorkflowJobs(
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
                ),
                NullLogger<GitHubWorkflowJobs>.Instance
            );
            var run = new WorkflowRun(
                42,
                "Rustkins/bot",
                9,
                "CI",
                "branch:main",
                "main",
                100,
                1,
                2,
                WorkflowConclusion.Failure,
                "abcdef",
                "https://github.com/Rustkins/bot/actions/runs/100"
            );
            Assert.Equal(["build", "test"], await source.GetFailedJobsAsync(run, default));
            Assert.Equal(2, handler.JobRequests.Count);
            Assert.All(
                handler.JobRequests,
                path => Assert.Contains("/runs/100/attempts/2/jobs", path)
            );
            Assert.DoesNotContain(
                handler.JobRequests,
                path => path.Contains("logs", StringComparison.Ordinal)
            );
            handler.FailJobs = true;
            Assert.Empty(await source.GetFailedJobsAsync(run, default));
        }
        finally
        {
            File.Delete(keyPath);
        }
    }

    private sealed class JobsHandler : HttpMessageHandler
    {
        public List<string> JobRequests { get; } = [];
        public bool FailJobs { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri!.PathAndQuery;
            string json;
            if (path.Contains("access_tokens", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(
                    new { token = "test-token", expires_at = DateTimeOffset.UtcNow.AddHours(1) }
                );
            else if (path.Contains("/attempts/2/jobs", StringComparison.Ordinal))
            {
                JobRequests.Add(path);
                if (FailJobs)
                    return Task.FromResult(
                        new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    );
                var jobs = path.Contains("page=2", StringComparison.Ordinal)
                    ? new[] { new { name = "test", conclusion = "failure" } }
                    : Enumerable
                        .Range(0, 99)
                        .Select(index => new { name = $"success-{index}", conclusion = "success" })
                        .Append(new { name = "build", conclusion = "failure" })
                        .ToArray();
                json = JsonSerializer.Serialize(new { total_count = 101, jobs });
            }
            else
                throw new InvalidOperationException(path);
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                }
            );
        }
    }
}
