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
            if (
                await reconciler.FindAsync(
                    discord.Value.Channels.Activities,
                    marker,
                    digest.MarkerSince,
                    cancellationToken
                )
                is not null
            )
                continue;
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
        var title = $"**📋 Point activité — {date}**";
        if (digest.Activities.Count == 0)
            return
            [
                $"{title}\nAucune activité active ou mise à jour depuis le {digest.RecentSince:dd/MM/yyyy à HH:mm} UTC.",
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
            var profileHeader = $"\n\n**{DiscordText.Sanitize(group.Key, 100)}**";
            Append(profileHeader, profileHeader);
            foreach (var activity in group)
            {
                var line =
                    $"\n- **{DiscordText.Sanitize(activity.Title, 300)}** — {TypeLabel(activity.Type)} · {StatusLabel(activity.Status)}";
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
            current = new StringBuilder("**📋 Point activité (suite)**");
            current.Append(continuationValue);
        }
    }

    private static string TypeLabel(string type) =>
        type switch
        {
            "quick_task" => "tâche rapide",
            "feature" => "fonctionnalité",
            "bugfix" => "correction",
            "maintenance" => "maintenance",
            "documentation" => "documentation",
            "research" => "recherche",
            "other" => "autre",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

    private static string StatusLabel(string status) =>
        status switch
        {
            "in_progress" => "🟡 en cours",
            "blocked" => "🔴 bloquée",
            "paused" => "⏸️ en pause",
            "completed" => "🟢 terminée",
            "abandoned" => "⚫ abandonnée",
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    private static string Marker(DateOnly date, int index) =>
        $"[rustkins-activity:{date:yyyyMMdd}:{index}]";
}
