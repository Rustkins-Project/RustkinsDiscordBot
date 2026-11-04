using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Infrastructure.Activities;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.Tests;

public sealed class ActivityDigestTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Coordinator_KeepsActiveAndRecentlyFinishedActivities()
    {
        var source = new Activities([
            Activity("active", "Alexis", "in_progress", Now.AddDays(-10)),
            Activity("recent", "Timothy", "completed", Now.AddHours(-2)),
            Activity("old", "Loick", "completed", Now.AddDays(-2)),
        ]);
        var messages = new Messages();

        await new ActivityDigestCoordinator(source, messages).PublishAsync(
            new DateOnly(2026, 11, 4),
            Now,
            TimeSpan.FromHours(24),
            default
        );

        Assert.Collection(
            messages.Digest!.Activities,
            activity => Assert.Equal("active", activity.Id),
            activity => Assert.Equal("recent", activity.Id)
        );
    }

    [Fact]
    public void DiscordFormat_GroupsPeopleTranslatesValuesAndEscapesMentions()
    {
        var digest = new ActivityDigest(
            new DateOnly(2026, 11, 4),
            Now.AddHours(-24),
            [
                Activity("1", "Alexis", "blocked", Now, "Corriger @everyone", "bugfix"),
                Activity("2", "Timothy", "completed", Now, "Documenter", "documentation"),
            ]
        );

        var message = Assert.Single(DiscordActivityDigestMessages.Format(digest));

        Assert.Contains("Alexis", message);
        Assert.Contains("Timothy", message);
        Assert.Contains("correction · 🔴 bloquée", message);
        Assert.Contains("documentation · 🟢 terminée", message);
        Assert.Contains("@\u200beveryone", message);
        Assert.True(message.Length <= 2000);
    }

    [Fact]
    public void DiscordFormat_SplitsLargeDigestWithinDiscordLimit()
    {
        var activities = Enumerable
            .Range(1, 30)
            .Select(index =>
                Activity(
                    index.ToString(),
                    "Alexis",
                    "in_progress",
                    Now,
                    $"{index:00} {new string('x', 190)}"
                )
            )
            .ToArray();

        var messages = DiscordActivityDigestMessages.Format(
            new ActivityDigest(new DateOnly(2026, 11, 4), Now.AddHours(-24), activities)
        );

        Assert.True(messages.Count > 1);
        Assert.All(messages, message => Assert.True(message.Length <= 1950));
        Assert.Equal(30, messages.Sum(message => message.Count(character => character == '-')));
    }

    [Fact]
    public void Schedule_UsesConfiguredParisLocalTimeAcrossDaylightSavingTime()
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");

        var winter = DailyActivitySchedule.Next(
            new DateTimeOffset(2026, 11, 4, 7, 30, 0, TimeSpan.Zero),
            new TimeOnly(9, 0),
            timeZone
        );
        var summer = DailyActivitySchedule.Next(
            new DateTimeOffset(2026, 7, 4, 6, 30, 0, TimeSpan.Zero),
            new TimeOnly(9, 0),
            timeZone
        );

        Assert.Equal(new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero), winter);
        Assert.Equal(new DateTimeOffset(2026, 7, 4, 7, 0, 0, TimeSpan.Zero), summer);
    }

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
        Assert.Equal("bugfix", activity.Type);
        Assert.Equal("in_progress", activity.Status);
        Assert.Contains(
            handler.Paths,
            path => path.EndsWith("/git/trees/main?recursive=1", StringComparison.Ordinal)
        );
        Assert.Contains(
            handler.Paths,
            path => path.EndsWith("/git/blobs/abc123", StringComparison.Ordinal)
        );
    }

    private static ProjectActivity Activity(
        string id,
        string profile,
        string status,
        DateTimeOffset updatedAt,
        string? title = null,
        string type = "feature"
    ) => new(id, profile, title ?? id, type, status, updatedAt);

    private sealed class Activities(IReadOnlyList<ProjectActivity> values) : IProjectActivitySource
    {
        public Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(values);
    }

    private sealed class Messages : IActivityDigestMessages
    {
        public ActivityDigest? Digest { get; private set; }

        public Task SendAsync(ActivityDigest digest, CancellationToken cancellationToken)
        {
            Digest = digest;
            return Task.CompletedTask;
        }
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
