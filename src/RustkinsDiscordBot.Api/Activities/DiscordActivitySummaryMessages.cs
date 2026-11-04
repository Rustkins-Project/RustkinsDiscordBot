using System.Text;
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
    private const int MaximumContentLength = 1950;

    public async Task SendAsync(
        ActivityDigest digest,
        ActivityDailySummary summary,
        CancellationToken cancellationToken
    )
    {
        var messages = Format(digest, summary);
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

    public static IReadOnlyList<string> Format(ActivityDigest digest, ActivityDailySummary summary)
    {
        var lines = new List<string>
        {
            $"**🤖 Résumé IA du daily — {digest.ReportDate:dd/MM/yyyy}**",
            DiscordText.Sanitize(summary.Overview, 900),
        };
        AddSection(lines, "✅ Terminé", summary.Completed);
        AddSection(lines, "🔄 En cours", summary.InProgress);
        AddSection(lines, "⛔ Blocages", summary.Blockers);
        AddSection(lines, "👀 Points d’attention", summary.Attention);

        var messages = new List<string>();
        var current = new StringBuilder();
        foreach (var line in lines)
        {
            var separator = current.Length == 0 ? "" : "\n";
            if (current.Length + separator.Length + line.Length > MaximumContentLength)
            {
                messages.Add(current.ToString());
                current = new StringBuilder("**🤖 Résumé IA du daily (suite)**");
                separator = "\n";
            }
            current.Append(separator).Append(line);
        }
        if (current.Length > 0)
            messages.Add(current.ToString());
        return messages;
    }

    private static void AddSection(
        ICollection<string> lines,
        string title,
        IReadOnlyList<string> items
    )
    {
        if (items.Count == 0)
            return;
        lines.Add("");
        lines.Add($"**{title}**");
        foreach (var item in items)
            lines.Add($"- {DiscordText.Sanitize(item, 400)}");
    }

    private static string Marker(DateOnly date, int index) =>
        $"[rustkins-activity-summary:{date:yyyyMMdd}:{index}]";
}
