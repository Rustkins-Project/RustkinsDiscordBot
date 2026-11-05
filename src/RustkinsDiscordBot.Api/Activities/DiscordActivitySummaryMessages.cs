using System.Globalization;
using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Application.Discord;

namespace RustkinsDiscordBot.Api.Activities;

public sealed class DiscordActivitySummaryMessages(
    RestClient client,
    DiscordMessageReconciler reconciler,
    IOptions<DiscordOptions> discord
) : IActivitySummaryMessages
{
    public async Task SendAsync(
        ActivityDigest digest,
        ActivityDailySummary summary,
        CancellationToken cancellationToken
    )
    {
        var pages = Format(digest, summary);
        for (var index = 0; index < pages.Count; index++)
        {
            var marker = Marker(digest.ReportDate, index);
            var page = pages[index];
            var existing = await reconciler.FindAsync(
                discord.Value.Channels.Activities,
                marker,
                digest.MarkerSince,
                cancellationToken
            );
            if (existing is not null)
            {
                await client.ModifyMessageAsync(
                    discord.Value.Channels.Activities,
                    existing.Id,
                    message =>
                        message
                            .WithContent($"{page.Content}\n{marker}")
                            .WithEmbeds(page.Embeds)
                            .WithAllowedMentions(AllowedMentionsProperties.None),
                    cancellationToken: cancellationToken
                );
                continue;
            }
            await client.SendMessageAsync(
                discord.Value.Channels.Activities,
                new MessageProperties()
                    .WithContent($"{page.Content}\n{marker}")
                    .WithEmbeds(page.Embeds)
                    .WithAllowedMentions(AllowedMentionsProperties.None),
                cancellationToken: cancellationToken
            );
        }
    }

    public static IReadOnlyList<ActivitySummaryPage> Format(
        ActivityDigest digest,
        ActivityDailySummary summary
    )
    {
        var date = summary.ActivityDate.ToString(
            "d MMMM yyyy",
            CultureInfo.GetCultureInfo("fr-FR")
        );
        var heading =
            summary.PeriodStart is { } start && summary.PeriodEnd is { } end
                ? $"**Compte rendu du {start:dd/MM/yyyy à HH:mm} au {end:dd/MM/yyyy à HH:mm} (heure locale)**"
                : $"**Compte rendu de la journée du {date}**";
        if (summary.Members.Count == 0)
            return [new ActivitySummaryPage($"{heading}\n{summary.Overview}", [])];

        return summary
            .Members.Select(member =>
            {
                var content =
                    heading + "\n" + DiscordText.SanitizeWithoutEmoji(summary.Overview, 900);
                var embed = new EmbedProperties()
                    .WithTitle(DiscordText.SanitizeWithoutEmoji(member.Profile, 200))
                    .WithFields([
                        Field(
                            "Travaux terminés",
                            member.Completed,
                            "Aucun travail terminé déclaré."
                        ),
                        Field(
                            "Travaux en cours",
                            member.InProgress,
                            "Aucun travail en cours déclaré."
                        ),
                        Field("Blocages", member.Blockers, "Aucun blocage signalé."),
                        Field(
                            "Points de vigilance",
                            member.Attention,
                            "Aucun point de vigilance signalé."
                        ),
                    ]);
                return new ActivitySummaryPage(content, [embed]);
            })
            .ToArray();
    }

    private static EmbedFieldProperties Field(string name, string value, string emptyMessage) =>
        new EmbedFieldProperties()
            .WithName(name)
            .WithValue(
                string.IsNullOrWhiteSpace(value)
                    ? emptyMessage
                    : DiscordText.SanitizeWithoutEmoji(value, 900)
            )
            .WithInline(false);

    private static string Marker(DateOnly date, int index) =>
        $"Synthèse du {date:dd/MM/yyyy} — page {index + 1}";
}

public sealed record ActivitySummaryPage(string Content, IReadOnlyList<EmbedProperties> Embeds);
