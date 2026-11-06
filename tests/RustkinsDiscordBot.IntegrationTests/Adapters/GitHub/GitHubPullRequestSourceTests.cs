using System.Net;
using System.Text;
using System.Text.Json;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Domain.PullRequests;
using RustkinsDiscordBot.Infrastructure.GitHub;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class GitHubPullRequestSourceTests
{
    [Fact]
    public async Task GetAsync_AggregatesChecksAcrossAllPages()
    {
        using var handler = new GitHubHandler();
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.github.com/"),
        };
        var source = Source(client);

        var snapshot = await source.GetAsync(new PullRequestKey(42, "Rustkins/bot", 7), default);

        Assert.Equal("failed", snapshot.Checks);
        Assert.Equal(PullRequestState.Open, snapshot.State);
        Assert.Equal(["backend"], snapshot.RequestedTeams);
        Assert.Contains(handler.Requests, request => request.Contains("page=2"));
    }

    [Fact]
    public async Task GetAsync_RejectsReviewHistoryBeyondSupportedLimit()
    {
        using var handler = new GitHubHandler(fullReviewHistory: true);
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.github.com/"),
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Source(client).GetAsync(new PullRequestKey(42, "Rustkins/bot", 7), default)
        );

        Assert.Contains("2000", exception.Message);
        Assert.Contains(
            handler.Requests,
            request => request.Contains("per_page=1&page=2001", StringComparison.Ordinal)
        );
    }

    private static GitHubPullRequestSource Source(HttpClient client) =>
        new(new GitHubApiClient(client, new StaticTokenProvider()));

    private sealed class GitHubHandler(bool fullReviewHistory = false) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri!.PathAndQuery;
            Requests.Add(path);
            string json;
            if (path.EndsWith("/pulls/7", StringComparison.Ordinal))
                json = """
                    {"base":{"repo":{"id":42},"ref":"main"},"head":{"sha":"abcd","ref":"feature"},"merged":false,"state":"open","draft":false,"requested_reviewers":[],"requested_teams":[{"slug":"backend"}],"title":"Example","user":{"login":"alice"},"body":"Body","html_url":"https://github.com/Rustkins/bot/pull/7","created_at":"2026-11-01T00:00:00Z","comments":0,"review_comments":0}
                    """;
            else if (path.Contains("/reviews", StringComparison.Ordinal))
                json = fullReviewHistory
                    ? JsonSerializer.Serialize(
                        Enumerable
                            .Range(
                                0,
                                path.Contains("per_page=1&", StringComparison.Ordinal) ? 1 : 100
                            )
                            .Select(index => new { id = index })
                    )
                    : "[]";
            else if (path.Contains("check-runs", StringComparison.Ordinal))
            {
                var secondPage = path.Contains("page=2", StringComparison.Ordinal);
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

    private sealed class StaticTokenProvider : IGitHubInstallationTokenProvider
    {
        public Task<string> GetTokenAsync(CancellationToken cancellationToken) =>
            Task.FromResult("test-installation-token");
    }
}
