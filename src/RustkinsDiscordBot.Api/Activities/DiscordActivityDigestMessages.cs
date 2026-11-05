using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Application.Discord;

namespace RustkinsDiscordBot.Api.Activities;

public sealed class DiscordActivityDigestMessages(
    RestClient client,
    DiscordMessageReconciler reconciler,
    IOptions<DiscordOptions> discord
) : IActivityDigestMessages
{
    private const int MaximumContentLength = 1950;

    public async Task SendAsync(ActivityDigest digest, CancellationToken cancellationToken)
    {
        var messages = Format(digest);
        for (var index = 0; index < messages.Count; index++)
        {
            var marker = Marker(digest.ReportDate, index);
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
                            .WithContent($"{messages[index]}\n{marker}")
                            .WithAllowedMentions(AllowedMentionsProperties.None),
                    cancellationToken: cancellationToken
                );
                continue;
            }
            await client.SendMessageAsync(
                discord.Value.Channels.Activities,
                new MessageProperties()
                    .WithContent($"{messages[index]}\n{marker}")
                    .WithAllowedMentions(AllowedMentionsProperties.None),
                cancellationToken: cancellationToken
            );
        }
    }

    public static IReadOnlyList<string> Format(ActivityDigest digest)
    {
        var date = digest.ReportDate.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        var title = $"**Point d’activité — {date}**";
        if (digest.Activities.Count == 0)
            return
            [
                $"{title}\nAucune activité active ou mise à jour depuis le {digest.RecentSince:dd/MM/yyyy à HH:mm} (heure locale).",
            ];

        var messages = new List<string>();
        var current = new StringBuilder(title);
        foreach (
            var group in digest.Activities.GroupBy(
                activity => activity.Profile,
                StringComparer.OrdinalIgnoreCase
            )
        )
        {
            var profileHeader = $"\n\n**{DiscordText.SanitizeWithoutEmoji(group.Key, 100)}**";
            Append(profileHeader, profileHeader);
            foreach (var activity in group)
            {
                var line =
                    $"\n- **{DiscordText.SanitizeWithoutEmoji(activity.Title, 300)}** — {TypeLabel(activity.Type)} · {StatusLabel(activity.Status)}";
                Append(line, profileHeader + line);
            }
        }
        if (current.Length > 0)
            messages.Add(current.ToString());
        return messages;

        void Append(string value, string continuationValue)
        {
            if (current.Length + value.Length <= MaximumContentLength)
            {
                current.Append(value);
                return;
            }
            messages.Add(current.ToString());
            current = new StringBuilder("**Point d’activité (suite)**");
            current.Append(continuationValue);
        }
    }

    private static string TypeLabel(string type) =>
        type switch
        {
            "quick_task" => "Tâche rapide",
            "feature" => "Fonctionnalité",
            "bugfix" => "Correction",
            "maintenance" => "Maintenance",
            "documentation" => "Documentation",
            "research" => "Recherche",
            "other" => "Autre",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

    private static string StatusLabel(string status) =>
        status switch
        {
            "in_progress" => "🟡 En cours",
            "blocked" => "🔴 Bloquée",
            "paused" => "⏸️ En pause",
            "completed" => "🟢 Terminée",
            "abandoned" => "⚫ Abandonnée",
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    private static string Marker(DateOnly date, int index) =>
        $"Détail des activités du {date:dd/MM/yyyy} — page {index + 1}";
}
