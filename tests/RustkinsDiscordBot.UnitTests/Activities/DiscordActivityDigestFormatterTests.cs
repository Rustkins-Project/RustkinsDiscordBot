using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordActivityDigestFormatterTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);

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

    private static ProjectActivity Activity(
        string id,
        string profile,
        string status,
        DateTimeOffset updatedAt,
        string? title = null,
        string type = "feature"
    ) =>
        new(
            id,
            profile,
            title ?? id,
            ActivityTypeValues.Parse(type),
            ActivityStatusValues.Parse(status),
            updatedAt
        );
}
