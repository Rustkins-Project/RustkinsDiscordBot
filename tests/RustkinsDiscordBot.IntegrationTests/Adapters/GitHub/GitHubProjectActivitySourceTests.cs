using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Infrastructure.Activities;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class GitHubProjectActivitySourceTests
{
    [Fact]
    public async Task GitHubSource_ReadsMarkdownActivityFrontmatterFromRepositoryTree()
    {
        using var handler = new ActivityHandler();
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.github.com/"),
        };
        var source = new GitHubProjectActivitySource(
            new GitHubApiClient(client, new TokenProvider()),
            Options.Create(
                new ActivityDigestOptions
                {
                    Repository = "Rustkins-Project/RustkinsActivity",
                    Branch = "main",
                }
            )
        );

        var activity = Assert.Single(await source.GetAsync(default));

        Assert.Equal("activity-123", activity.Id);
        Assert.Equal("Alexis", activity.Profile);
        Assert.Equal("Corriger le rapport", activity.Title);
        Assert.Equal(ActivityType.Bugfix, activity.Type);
        Assert.Equal(ActivityStatus.InProgress, activity.Status);
        Assert.Equal("Corriger la génération du rapport.", activity.Summary);
        Assert.Contains("Tests ajoutés", activity.Journal);
        Assert.Equal("Attente de la validation humaine.", activity.Blockers);
        Assert.Equal("Les tests passent.", activity.Result);
        Assert.Contains(
            handler.Paths,
            path => path.EndsWith("/git/trees/main?recursive=1", StringComparison.Ordinal)
        );
        Assert.Contains(
            handler.Paths,
            path => path.EndsWith("/git/blobs/abc123", StringComparison.Ordinal)
        );
    }

    private sealed class TokenProvider : IGitHubInstallationTokenProvider
    {
        public Task<string> GetTokenAsync(CancellationToken cancellationToken) =>
            Task.FromResult("test-token");
    }

    private sealed class ActivityHandler : HttpMessageHandler
    {
        private const string Markdown = """
            ---
            id: "activity-123"
            title: "Corriger le rapport"
            profile: "Alexis"
            author: "alexis"
            agent: "codex"
            repository: "Rustkins-Project/RustkinsDiscordBot"
            type: "bugfix"
            status: "in_progress"
            work_item_id: null
            started_at: "2026-11-04T07:00:00Z"
            updated_at: "2026-11-04T08:00:00Z"
            finished_at: null
            pull_requests: []
            ---

            # Corriger le rapport

            ## Résumé

            Corriger la génération du rapport.

            ## Journal

            - Tests ajoutés.

            ## Blocages et dépendances

            Attente de la validation humaine.

            ## Résultat et vérifications

            Les tests passent.
            """;

        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri!.PathAndQuery;
            Paths.Add(path);
            var json = path switch
            {
                var value when value.Contains("/git/trees/main", StringComparison.Ordinal) =>
                    "{\"truncated\":false,\"tree\":[{\"path\":\"README.md\",\"type\":\"blob\",\"sha\":\"readme\"},{\"path\":\"activities/2026/11/Alexis/activity-123.md\",\"type\":\"blob\",\"sha\":\"abc123\"}]}",
                var value when value.Contains("/git/blobs/abc123", StringComparison.Ordinal) =>
                    $"{{\"encoding\":\"base64\",\"content\":\"{Convert.ToBase64String(Encoding.UTF8.GetBytes(Markdown))}\"}}",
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
