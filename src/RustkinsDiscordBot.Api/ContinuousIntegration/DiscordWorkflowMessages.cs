using System.Text;
using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.ContinuousIntegration;

using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;

namespace RustkinsDiscordBot.Api.ContinuousIntegration;

public sealed class DiscordWorkflowMessages(RestClient client, IOptions<DiscordOptions> options)
    : IWorkflowMessages
{
    public async Task SendAsync(
        WorkflowNotification notification,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.CiAlerts;
        if (await ExistsAsync(notification, cancellationToken))
            return;
        await client.SendMessageAsync(
            channelId,
            new MessageProperties()
                .WithContent(Format(notification))
                .WithAllowedMentions(AllowedMentionsProperties.None),
            cancellationToken: cancellationToken
        );
    }

    public async Task<bool> ExistsAsync(
        WorkflowNotification notification,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.CiAlerts;
        var marker = Marker(notification.Id);
        var bot = await client.GetCurrentUserAsync(cancellationToken: cancellationToken);
        await foreach (var message in client.GetMessagesAsync(channelId))
            if (
                message.Author.Id == bot.Id
                && message.Content.EndsWith(marker, StringComparison.Ordinal)
            )
                return true;
        return false;
    }

    public static string Format(WorkflowNotification notification)
    {
        var run = notification.Run;
        var title =
            notification.Kind == "failure"
                ? "🔴 Échec GitHub Actions"
                : "🟢 GitHub Actions rétabli";
        var builder = new StringBuilder();
        builder.AppendLine($"**{title} · {Safe(run.Repository, 120)}**");
        builder.AppendLine($"Workflow : {Safe(run.WorkflowName, 150)} · {Safe(run.RefLabel, 150)}");
        builder.AppendLine(
            $"Run #{run.RunNumber}, tentative {run.Attempt} · SHA {Safe(run.HeadSha[..Math.Min(7, run.HeadSha.Length)], 7)}"
        );
        builder.AppendLine($"Statut : {run.Conclusion}");
        var marker = Marker(notification.Id);
        var footer = $"{run.Url}\n{marker}";
        if (notification.Kind == "failure" && notification.FailedJobs.Count > 0)
        {
            builder.AppendLine("Jobs échoués :");
            for (var index = 0; index < notification.FailedJobs.Count; index++)
            {
                var line = $"- {Safe(notification.FailedJobs[index], 120)}\n";
                if (builder.Length + line.Length + footer.Length + 60 > 1900)
                {
                    builder.AppendLine(
                        $"… +{notification.FailedJobs.Count - index} jobs (voir GitHub)"
                    );
                    break;
                }
                builder.Append(line);
            }
        }
        var text = builder.ToString();
        if (text.Length + footer.Length > 2000)
            throw new InvalidOperationException(
                "Workflow notification exceeds Discord message limit."
            );
        return text + footer;
    }

    private static string Safe(string value, int maximum) =>
        (value.Length > maximum ? value[..maximum] + "…" : value).Replace(
            "@",
            "@​",
            StringComparison.Ordinal
        );

    private static string Marker(Guid id) => $"[rustkins-ci:{id:N}]";
}
