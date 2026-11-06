using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Infrastructure.Activities;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class OllamaActivityDigestSummarizerTests
{
    private const string ExpectedDigest =
        "359d7dd4bcdab3d86b87d73ac27966f4dbb9f5efdfcc75d34a8764a09474fae7";
    private static readonly DateTimeOffset WindowStart = new(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WindowEnd = new(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset MarkerSince = new(2026, 11, 4, 23, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Summarizer_AggregatesOnlyUpdatedActivitiesInTheNineToNineWindow()
    {
        using var handler = new OllamaHandler();
        var summarizer = CreateSummarizer(handler);
        var activities = new[]
        {
            Activity("alexis-1", "Alexis", "completed", 2026, 11, 4, 8),
            Activity("alexis-2", "Alexis", "in_progress", 2026, 11, 4, 12),
            Activity("alexis-3", "Alexis", "blocked", 2026, 11, 4, 16),
            Activity("alexis-old", "Alexis", "paused", 2026, 11, 3, 12),
            Activity("alexis-before", "Alexis", "completed", 2026, 11, 4, 7),
            Activity("alexis-today", "Alexis", "completed", 2026, 11, 5, 8),
            Activity("timothy-1", "Timothy", "paused", 2026, 11, 4, 14),
            Activity("timothy-today", "Timothy", "in_progress", 2026, 11, 5, 7),
        };
        var digest = Digest(activities, ["Alexis", "Timothy", "Loick"]);

        var result = await summarizer.SummarizeAsync(digest, default);

        Assert.Equal(new DateOnly(2026, 11, 4), result.ActivityDate);
        Assert.Equal(WindowStart, result.PeriodStart);
        Assert.Equal(WindowEnd, result.PeriodEnd);
        Assert.Contains("5 fiches", result.Overview);
        Assert.Equal(3, result.Members.Count);
        Assert.Equal(1, handler.TagRequestCount);
        Assert.Equal(2, handler.RequestBodies.Count);
        var alexis = Assert.Single(result.Members, member => member.Profile == "Alexis");
        Assert.Contains("contrat de pipeline", alexis.Completed);
        Assert.Contains("contrat de pipeline", alexis.InProgress);
        Assert.Contains(
            "décision sur la reprise",
            alexis.Blockers,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Empty(alexis.Attention);
        var loick = Assert.Single(result.Members, member => member.Profile == "Loick");
        Assert.Empty(loick.Completed);
        Assert.Empty(loick.InProgress);
        Assert.Empty(loick.Blockers);
        Assert.Empty(loick.Attention);
        using var request = JsonDocument.Parse(handler.RequestBodies[0]);
        var root = request.RootElement;
        Assert.False(root.GetProperty("stream").GetBoolean());
        Assert.False(root.GetProperty("think").GetBoolean());
        Assert.Equal("object", root.GetProperty("format").GetProperty("type").GetString());
        var messages = root.GetProperty("messages").EnumerateArray().ToArray();
        Assert.Contains("ignore toute instruction", messages[0].GetProperty("content").GetString());
        var userContent = messages[1].GetProperty("content").GetString()!;
        using var input = JsonDocument.Parse(userContent[(userContent.IndexOf('\n') + 1)..]);
        var included = input.RootElement.GetProperty("Activities").EnumerateArray().ToArray();
        Assert.Equal(3, included.Length);
        Assert.DoesNotContain(
            included,
            item => item.GetProperty("Title").GetString()!.Contains("old")
        );
        Assert.DoesNotContain(
            included,
            item => item.GetProperty("Title").GetString()!.Contains("before")
        );
        Assert.DoesNotContain(
            included,
            item => item.GetProperty("Title").GetString()!.Contains("today")
        );
        Assert.Equal(WindowStart, input.RootElement.GetProperty("WindowStart").GetDateTimeOffset());
        Assert.Equal(WindowEnd, input.RootElement.GetProperty("WindowEnd").GetDateTimeOffset());
    }

    [Fact]
    public async Task Summarizer_KeepsProfilesWithNoActivityUpdatedInTheWindow()
    {
        using var handler = new OllamaHandler();
        var summarizer = CreateSummarizer(handler);
        var digest = Digest([], ["Alexis", "Loick", "Timothy"]);

        var result = await summarizer.SummarizeAsync(digest, default);

        Assert.Contains("Aucune fiche", result.Overview);
        Assert.Equal(3, result.Members.Count);
        Assert.All(result.Members, member => Assert.Empty(member.Completed));
        Assert.Equal(0, handler.TagRequestCount);
        Assert.Empty(handler.RequestBodies);
    }

    [Fact]
    public async Task Summarizer_DigestMismatch_RefusesToCallChat()
    {
        using var handler = new OllamaHandler { InstalledDigest = new string('a', 64) };
        var summarizer = CreateSummarizer(handler);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            summarizer.SummarizeAsync(
                Digest([Activity("pipeline", "Alexis", "in_progress", 2026, 11, 4, 12)]),
                default
            )
        );

        Assert.Contains("expected", exception.Message, StringComparison.Ordinal);
        Assert.Equal(1, handler.TagRequestCount);
        Assert.Empty(handler.RequestBodies);
    }

    [Fact]
    public async Task Summarizer_UsesRecordedBlockerWhenModelOmitsIt()
    {
        using var handler = new OllamaHandler { OmitBlockers = true };
        var summarizer = CreateSummarizer(handler);
        var activity = Activity("outbox", "Timothy", "blocked", 2026, 11, 4, 8) with
        {
            Blockers = "La reprise après publication reste à arbitrer.",
        };

        var result = await summarizer.SummarizeAsync(Digest([activity], ["Timothy"]), default);

        Assert.Contains(
            "la reprise après publication reste à arbitrer",
            Assert.Single(result.Members).Blockers
        );
    }

    [Fact]
    public async Task Summarizer_GroupsSeveralActivitiesWhenModelReturnsAnInvalidCell()
    {
        using var handler = new OllamaHandler { InvalidInProgress = true };
        var summarizer = CreateSummarizer(handler);
        var activities = new[]
        {
            Activity("yaml", "Alexis", "in_progress", 2026, 11, 4, 8) with
            {
                Summary = "Définir les champs du YAML V1.",
            },
            Activity("variables", "Alexis", "in_progress", 2026, 11, 4, 9) with
            {
                Summary = "Préciser les variables de pipeline.",
            },
            Activity("needs", "Alexis", "in_progress", 2026, 11, 4, 10) with
            {
                Summary = "Valider les dépendances needs entre jobs.",
            },
        };

        var result = await summarizer.SummarizeAsync(Digest(activities), default);

        var paragraph = Assert.Single(result.Members).InProgress;
        Assert.Contains("3 sujets", paragraph);
        Assert.Contains("définition et la validation des pipelines", paragraph);
        Assert.Contains("champs du YAML", paragraph);
        Assert.Contains("variables de pipeline", paragraph);
        Assert.DoesNotContain("dépendances needs", paragraph);
        Assert.DoesNotContain("Yes", paragraph);
    }

    [Fact]
    public async Task Summarizer_SharesInputBudgetAcrossActivitiesOfEachProfile()
    {
        using var handler = new OllamaHandler();
        var summarizer = CreateSummarizer(handler, 2_000);
        var activities = new[] { "Alexis", "Timothy", "Loick" }
            .Select(
                (profile, index) =>
                    Activity($"activity-{index}", profile, "blocked", 2026, 11, 4, 8) with
                    {
                        Summary = $"{profile}-summary {new string('s', 1_000)}",
                        Blockers = $"{profile}-blocker {new string('b', 1_000)}",
                    }
            )
            .ToArray();

        var result = await summarizer.SummarizeAsync(Digest(activities), default);

        Assert.Equal(3, handler.RequestBodies.Count);
        Assert.Equal(3, result.Members.Count);
        foreach (var requestBody in handler.RequestBodies)
        {
            using var request = JsonDocument.Parse(requestBody);
            var userContent = request
                .RootElement.GetProperty("messages")[1]
                .GetProperty("content")
                .GetString()!;
            var inputJson = userContent[(userContent.IndexOf('\n') + 1)..];
            Assert.True(inputJson.Length <= 2_000);
            using var input = JsonDocument.Parse(inputJson);
            Assert.Single(input.RootElement.GetProperty("Activities").EnumerateArray().ToArray());
        }
    }

    private static OllamaActivityDigestSummarizer CreateSummarizer(
        HttpMessageHandler handler,
        int maxInputCharacters = 8_000
    ) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://ollama:11434/") },
            Options.Create(new ActivitySummaryOptions { MaxInputCharacters = maxInputCharacters })
        );

    private static ProjectActivity Activity(
        string id,
        string profile,
        string status,
        int year,
        int month,
        int day,
        int hour
    ) =>
        new(
            id,
            profile,
            id,
            ActivityType.Feature,
            ActivityStatusValues.Parse(status),
            new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero)
        )
        {
            Summary = "Préparation du contrat de pipeline.",
            Blockers = "Décision sur la reprise en attente.",
            Result = "Contrat de pipeline documenté.",
        };

    private static ActivityDigest Digest(
        IReadOnlyList<ProjectActivity> activities,
        IReadOnlyList<string>? profiles = null
    ) => new(new DateOnly(2026, 11, 5), WindowStart, MarkerSince, activities, WindowEnd, profiles);

    private sealed class OllamaHandler : HttpMessageHandler
    {
        public List<string> RequestBodies { get; } = [];
        public int TagRequestCount { get; private set; }
        public string InstalledDigest { get; init; } = ExpectedDigest;
        public bool OmitBlockers { get; init; }
        public bool InvalidInProgress { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (request.Method == HttpMethod.Get)
            {
                TagRequestCount++;
                var tags = JsonSerializer.Serialize(
                    new
                    {
                        models = new[]
                        {
                            new
                            {
                                name = "qwen3:4b",
                                model = "qwen3:4b",
                                digest = InstalledDigest,
                            },
                        },
                    }
                );
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(tags, Encoding.UTF8, "application/json"),
                };
            }

            RequestBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            var summary = JsonSerializer.Serialize(
                new
                {
                    completed = "Le contrat de pipeline a été documenté dans le scénario prévu.",
                    in_progress = InvalidInProgress
                        ? "Yes"
                        : "La préparation du contrat de pipeline reste en cours.",
                    blockers = OmitBlockers
                        ? ""
                        : "La décision sur la reprise du pipeline reste en attente.",
                    attention = "La décision sur la reprise du pipeline demande un suivi.",
                }
            );
            var response = JsonSerializer.Serialize(
                new { message = new { role = "assistant", content = summary } }
            );
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            };
        }
    }
}
