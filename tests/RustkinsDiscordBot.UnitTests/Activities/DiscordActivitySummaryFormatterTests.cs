using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordActivitySummaryFormatterTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);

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

        Assert.Contains("Compte rendu", page.Content);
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
}
