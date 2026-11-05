using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Application.Activities;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Activities;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.UnitTests;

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
        var store = new Store();
        var messages = new Messages();

        await Coordinator(source, store, messages)
            .PublishAsync(
                new DateOnly(2026, 11, 4),
                Now,
                Now.AddHours(-8),
                TimeSpan.FromHours(24),
                default
            );

        Assert.Collection(
            messages.Digest!.Activities,
            activity => Assert.Equal("active", activity.Id),
            activity => Assert.Equal("recent", activity.Id)
        );
        Assert.True(store.Value?.Published);
    }

    [Fact]
    public async Task Coordinator_UsesTheSameNineToNineWindowForUpdatedActivities()
    {
        var now = new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
        var windowStart = new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);
        var markerSince = new DateTimeOffset(2026, 11, 4, 23, 0, 0, TimeSpan.Zero);
        var source = new Activities([
            Activity("before-start", "Alexis", "completed", windowStart.AddMinutes(-1)),
            Activity("at-start", "Alexis", "completed", windowStart),
            Activity("before-end", "Loick", "completed", now.AddMinutes(-1)),
            Activity("at-end", "Loick", "completed", now),
            Activity("active", "Timothy", "in_progress", windowStart.AddDays(-3)),
        ]);
        var store = new Store();

        await Coordinator(source, store, new Messages())
            .PublishAsync(
                new DateOnly(2026, 11, 5),
                now,
                markerSince,
                TimeSpan.FromHours(24),
                default,
                windowStart,
                now
            );

        Assert.Equal(windowStart, store.Value?.Digest.RecentSince);
        Assert.Equal(now, store.Value?.Digest.RecentUntil);
        Assert.Equal(3, store.Value?.Digest.Profiles?.Count);
        Assert.Equal(
            new[] { "at-start", "before-end", "active" },
            store.Value?.Digest.Activities.Select(activity => activity.Id)
        );
    }

    [Fact]
    public async Task Coordinator_RetriesThePersistedSnapshotAndSkipsPublishedDigest()
    {
        var source = new Activities([Activity("original", "Alexis", "in_progress", Now)]);
        var store = new Store();
        var messages = new Messages { FailuresRemaining = 1 };
        var coordinator = Coordinator(source, store, messages);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coordinator.PublishAsync(
                new DateOnly(2026, 11, 4),
                Now,
                Now.AddHours(-8),
                TimeSpan.FromHours(24),
                default
            )
        );
        source.Values = [Activity("changed", "Timothy", "completed", Now)];
        await coordinator.PublishAsync(
            new DateOnly(2026, 11, 4),
            Now.AddHours(1),
            Now.AddHours(-8),
            TimeSpan.FromHours(24),
            default
        );

        Assert.Equal(1, source.Calls);
        Assert.All(
            messages.Digests,
            digest => Assert.Equal("original", Assert.Single(digest.Activities).Id)
        );
        var afterRestartSource = new Activities(source.Values);
        var afterRestartMessages = new Messages();
        await Coordinator(afterRestartSource, store, afterRestartMessages)
            .PublishAsync(
                new DateOnly(2026, 11, 4),
                Now.AddHours(2),
                Now.AddHours(-8),
                TimeSpan.FromHours(24),
                default
            );
        Assert.Equal(0, afterRestartSource.Calls);
        Assert.Empty(afterRestartMessages.Digests);
    }

    [Fact]
    public async Task Coordinator_PersistsGeneratedSummaryBeforeRetryingItsPublication()
    {
        var source = new Activities([Activity("active", "Alexis", "in_progress", Now)]);
        var store = new Store();
        var summarizer = new Summarizer();
        var summaryMessages = new SummaryMessages { FailuresRemaining = 1 };
        var coordinator = Coordinator(source, store, new Messages(), summarizer, summaryMessages);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coordinator.PublishAsync(
                new DateOnly(2026, 11, 4),
                Now,
                Now.AddHours(-8),
                TimeSpan.FromHours(24),
                default
            )
        );
        Assert.True(store.Value?.Published);
        Assert.NotNull(store.Value?.Summary);
        Assert.False(store.Value?.SummaryPublished);

        await coordinator.PublishAsync(
            new DateOnly(2026, 11, 4),
            Now.AddMinutes(15),
            Now.AddHours(-8),
            TimeSpan.FromHours(24),
            default
        );

        Assert.Equal(1, summarizer.Calls);
        Assert.Equal(2, summaryMessages.Summaries.Count);
        Assert.True(store.Value?.SummaryPublished);
    }

    [Fact]
    public void DiscordFormat_GroupsPeopleTranslatesValuesAndEscapesMentions()
    {
        var digest = new ActivityDigest(
            new DateOnly(2026, 11, 4),
            Now.AddHours(-24),
            Now.AddHours(-8),
            [
                Activity("1", "Alexis", "blocked", Now, "Corriger @everyone 🔴", "bugfix"),
                Activity("2", "Timothy", "completed", Now, "Documenter", "documentation"),
            ]
        );

        var message = Assert.Single(DiscordActivityDigestMessages.Format(digest));

        Assert.Contains("Alexis", message);
        Assert.Contains("Timothy", message);
        Assert.Contains("Corriger @\u200beveryone", message);
        Assert.Contains("🔴 Bloquée", message);
        Assert.DoesNotContain("🔴**", message);
        Assert.Contains("🟢 Terminée", message);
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
            new ActivityDigest(
                new DateOnly(2026, 11, 4),
                Now.AddHours(-24),
                Now.AddHours(-8),
                activities
            )
        );

        Assert.True(messages.Count > 1);
        Assert.All(messages, message => Assert.True(message.Length <= 1950));
        Assert.Equal(30, messages.Sum(message => message.Count(character => character == '-')));
    }

    [Fact]
    public void DiscordSummaryFormat_UsesFourFieldsPerPersonAndSanitizesMentions()
    {
        var digest = new ActivityDigest(
            new DateOnly(2026, 11, 4),
            Now.AddHours(-24),
            Now.AddHours(-8),
            []
        );
        var summary = new ActivityDailySummary(
            new DateOnly(2026, 11, 3),
            "L'équipe progresse sur @everyone. ✅",
            [
                new ActivityMemberSummary(
                    "Alexis",
                    "Rapport livré 🟢",
                    "Tests en cours",
                    "Validation attendue",
                    ""
                ),
            ],
            new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.FromHours(1)),
            new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.FromHours(1))
        );

        var page = Assert.Single(DiscordActivitySummaryMessages.Format(digest, summary));
        var embed = Assert.Single(page.Embeds);
        var fields = embed.Fields?.ToArray() ?? [];

        Assert.Contains("03/11/2026 à 09:00 au 04/11/2026 à 09:00", page.Content);
        Assert.Contains("@\u200beveryone", page.Content);
        Assert.DoesNotContain("✅", page.Content);
        Assert.Equal("Alexis", embed.Title);
        Assert.Equal(4, fields.Length);
        Assert.Equal("Travaux terminés", fields[0].Name);
        Assert.Contains("Rapport livré", fields[0].Value);
        Assert.DoesNotContain("🟢", fields[0].Value);
        Assert.Equal("Aucun point de vigilance signalé.", fields[3].Value);
    }

    [Fact]
    public void DiscordSummaryFormat_CreatesOneTableLikeEmbedPerPerson()
    {
        var digest = new ActivityDigest(
            new DateOnly(2026, 11, 4),
            Now.AddHours(-24),
            Now.AddHours(-8),
            []
        );
        var summary = new ActivityDailySummary(
            new DateOnly(2026, 11, 3),
            "Trois personnes concernées.",
            [
                new ActivityMemberSummary("Alexis", "Livraison du YAML.", "", "", ""),
                new ActivityMemberSummary("Loick", "", "Travail sur le worker.", "", ""),
                new ActivityMemberSummary("Timothy", "", "", "Décision sur l'outbox attendue.", ""),
            ]
        );

        var pages = DiscordActivitySummaryMessages.Format(digest, summary);

        Assert.Equal(3, pages.Count);
        Assert.Equal(
            new[] { "Alexis", "Loick", "Timothy" },
            pages.Select(page => page.Embeds[0].Title)
        );
        Assert.All(pages, page => Assert.Equal(4, page.Embeds[0].Fields?.Count()));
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
        Assert.Equal(
            new DateTimeOffset(2026, 11, 3, 23, 0, 0, TimeSpan.Zero),
            DailyActivitySchedule.StartOfDay(new DateOnly(2026, 11, 4), timeZone)
        );
        Assert.Equal(
            new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.FromHours(1)),
            DailyActivitySchedule.AtLocalTime(
                new DateOnly(2026, 11, 4),
                new TimeOnly(9, 0),
                timeZone
            )
        );
        Assert.Equal(
            new DateTimeOffset(2026, 7, 4, 9, 0, 0, TimeSpan.FromHours(2)),
            DailyActivitySchedule.AtLocalTime(
                new DateOnly(2026, 7, 4),
                new TimeOnly(9, 0),
                timeZone
            )
        );
        var springStart = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 3, 28),
            new TimeOnly(9, 0),
            timeZone
        );
        var springEnd = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 3, 29),
            new TimeOnly(9, 0),
            timeZone
        );
        var autumnStart = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 10, 24),
            new TimeOnly(9, 0),
            timeZone
        );
        var autumnEnd = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 10, 25),
            new TimeOnly(9, 0),
            timeZone
        );
        Assert.Equal(TimeSpan.FromHours(23), springEnd - springStart);
        Assert.Equal(TimeSpan.FromHours(25), autumnEnd - autumnStart);

        var hostIndependentTimeZone = TimeZoneInfo.CreateCustomTimeZone(
            "Host-independent test zone",
            TimeSpan.FromMinutes(345),
            "Host-independent test zone",
            "Host-independent test zone"
        );
        Assert.Equal(
            new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.FromMinutes(345)),
            DailyActivitySchedule.AtLocalTime(
                new DateOnly(2026, 11, 4),
                new TimeOnly(9, 0),
                hostIndependentTimeZone
            )
        );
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

    [Fact]
    public async Task SqliteStore_PersistsTheExactSnapshotAndPublicationState()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new BotDbContext(
            new DbContextOptionsBuilder<BotDbContext>().UseSqlite(connection).Options
        );
        await db.Database.MigrateAsync();
        var store = new SqliteActivityDigestStore(db);
        var digest = new ActivityDigest(
            new DateOnly(2026, 11, 4),
            Now.AddHours(-24),
            Now.AddHours(-8),
            [Activity("persisted", "Alexis", "in_progress", Now)]
        );

        await store.CreateAsync(digest, default);
        var pending = await store.GetAsync(digest.ReportDate, default);
        await store.MarkPublishedAsync(digest.ReportDate, default);
        var summary = new ActivityDailySummary(
            digest.ReportDate.AddDays(-1),
            "Vue d'ensemble",
            [new ActivityMemberSummary("Alexis", "Livré", "", "", "")]
        );
        await store.SaveSummaryAsync(digest.ReportDate, summary, default);
        await store.MarkSummaryPublishedAsync(digest.ReportDate, default);
        var published = await store.GetAsync(digest.ReportDate, default);

        Assert.False(pending?.Published);
        Assert.Equal(digest.ReportDate, pending?.Digest.ReportDate);
        Assert.Equal(digest.RecentSince, pending?.Digest.RecentSince);
        Assert.Equal(digest.MarkerSince, pending?.Digest.MarkerSince);
        Assert.Equal("persisted", Assert.Single(pending!.Digest.Activities).Id);
        Assert.True(published?.Published);
        Assert.Equal("persisted", Assert.Single(published!.Digest.Activities).Id);
        Assert.True(published.SummaryPublished);
        Assert.Equal("Vue d'ensemble", published.Summary?.Overview);
    }

    private static ActivityDigestCoordinator Coordinator(
        IProjectActivitySource source,
        IActivityDigestStore store,
        IActivityDigestMessages messages,
        IActivityDigestSummarizer? summarizer = null,
        IActivitySummaryMessages? summaryMessages = null
    ) =>
        new(
            source,
            store,
            messages,
            summarizer ?? new DisabledActivityDigestSummarizer(),
            summaryMessages ?? new SummaryMessages()
        );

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
        public IReadOnlyList<ProjectActivity> Values { get; set; } = values;
        public int Calls { get; private set; }

        public Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Read());

        private IReadOnlyList<ProjectActivity> Read()
        {
            Calls++;
            return Values;
        }
    }

    private sealed class Messages : IActivityDigestMessages
    {
        public List<ActivityDigest> Digests { get; } = [];
        public ActivityDigest? Digest => Digests.LastOrDefault();
        public int FailuresRemaining { get; set; }

        public Task SendAsync(ActivityDigest digest, CancellationToken cancellationToken)
        {
            Digests.Add(digest);
            if (FailuresRemaining-- > 0)
                throw new InvalidOperationException("Discord unavailable");
            return Task.CompletedTask;
        }
    }

    private sealed class Store : IActivityDigestStore
    {
        public StoredActivityDigest? Value { get; private set; }

        public Task<StoredActivityDigest?> GetAsync(
            DateOnly reportDate,
            CancellationToken cancellationToken
        ) => Task.FromResult(Value?.Digest.ReportDate == reportDate ? Value : null);

        public Task<StoredActivityDigest> CreateAsync(
            ActivityDigest digest,
            CancellationToken cancellationToken
        )
        {
            Value ??= new StoredActivityDigest(digest, false, null, false);
            return Task.FromResult(Value);
        }

        public Task MarkPublishedAsync(DateOnly reportDate, CancellationToken cancellationToken)
        {
            if (Value?.Digest.ReportDate == reportDate)
                Value = Value with { Published = true };
            return Task.CompletedTask;
        }

        public Task<ActivityDailySummary> SaveSummaryAsync(
            DateOnly reportDate,
            ActivityDailySummary summary,
            CancellationToken cancellationToken
        )
        {
            if (Value?.Digest.ReportDate != reportDate)
                throw new InvalidOperationException();
            Value = Value with { Summary = Value.Summary ?? summary };
            return Task.FromResult(Value.Summary);
        }

        public Task MarkSummaryPublishedAsync(
            DateOnly reportDate,
            CancellationToken cancellationToken
        )
        {
            if (Value?.Digest.ReportDate == reportDate)
                Value = Value with { SummaryPublished = true };
            return Task.CompletedTask;
        }
    }

    private sealed class Summarizer : IActivityDigestSummarizer
    {
        public bool Enabled => true;
        public int Calls { get; private set; }

        public Task<ActivityDailySummary> SummarizeAsync(
            ActivityDigest digest,
            CancellationToken cancellationToken
        )
        {
            Calls++;
            return Task.FromResult(
                new ActivityDailySummary(
                    digest.ReportDate.AddDays(-1),
                    "Résumé",
                    [new ActivityMemberSummary("Alexis", "", "Travail en cours", "", "")]
                )
            );
        }
    }

    private sealed class SummaryMessages : IActivitySummaryMessages
    {
        public List<ActivityDailySummary> Summaries { get; } = [];
        public int FailuresRemaining { get; set; }

        public Task SendAsync(
            ActivityDigest digest,
            ActivityDailySummary summary,
            CancellationToken cancellationToken
        )
        {
            Summaries.Add(summary);
            if (FailuresRemaining-- > 0)
                throw new InvalidOperationException("Discord unavailable");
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
