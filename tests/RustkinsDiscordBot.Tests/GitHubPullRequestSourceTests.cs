using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Infrastructure.GitHub;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.Tests;

public sealed class GitHubPullRequestSourceTests
{
    [Fact]
    public async Task GetAsync_AggregatesChecksAcrossAllPages()
    {
        var keyPath = Path.Combine(Path.GetTempPath(), $"rustkins-test-{Guid.NewGuid():N}.pem");
        using var rsa = RSA.Create(2048);
        await File.WriteAllTextAsync(keyPath, rsa.ExportRSAPrivateKeyPem());
        try
        {
            using var handler = new GitHubHandler();
            using var client = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.github.com/"),
            };
            var source = new GitHubPullRequestSource(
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
            var snapshot = await source.GetAsync(
                new PullRequestKey(42, "Rustkins/bot", 7),
                default
            );
            Assert.Equal("failed", snapshot.Checks);
            Assert.Contains("page=2", handler.Requests);
        }
        finally
        {
            File.Delete(keyPath);
        }
    }

    private sealed class GitHubHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri!.PathAndQuery;
            string json;
            if (path.Contains("access_tokens", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(
                    new
                    {
                        token = "test-installation-token",
                        expires_at = DateTimeOffset.UtcNow.AddHours(1),
                    }
                );
            else if (path.EndsWith("/pulls/7", StringComparison.Ordinal))
                json = """
                    {"base":{"repo":{"id":42},"ref":"main"},"head":{"sha":"abcd","ref":"feature"},"merged":false,"state":"open","draft":false,"requested_reviewers":[],"title":"Example","user":{"login":"alice"},"body":"Body","html_url":"https://github.com/Rustkins/bot/pull/7","created_at":"2026-11-01T00:00:00Z","comments":0,"review_comments":0}
                    """;
            else if (path.Contains("/reviews", StringComparison.Ordinal))
                json = "[]";
            else if (path.Contains("check-runs", StringComparison.Ordinal))
            {
                var secondPage = path.Contains("page=2", StringComparison.Ordinal);
                Requests.Add(secondPage ? "page=2" : "page=1");
                var runs = secondPage
                    ? new[] { new { status = "completed", conclusion = "failure" } }
                    : Enumerable
                        .Range(0, 100)
                        .Select(_ => new { status = "completed", conclusion = "success" })
                        .ToArray();
                json = JsonSerializer.Serialize(new { total_count = 101, check_runs = runs });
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
