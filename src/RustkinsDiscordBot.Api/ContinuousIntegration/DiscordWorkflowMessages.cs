using System.Text;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Application.Discord;
using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.Api.ContinuousIntegration;

public sealed class DiscordWorkflowMessages(
    IDiscordRestClient client,
    DiscordMessageReconciler reconciler,
    IOptions<DiscordOptions> options
) : IWorkflowMessages
{
    public async Task SendAsync(
        WorkflowNotification notification,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.CiAlerts;
        if (await ExistsAsync(notification, cancellationToken))
            return;
        var marker = Marker(notification.Id);
        await client.CreateForumPostAsync(
            channelId,
            ForumPostName.WithMarker(
                $"GitHub Actions · {notification.Run.Repository} · {notification.Run.WorkflowName}",
                marker
            ),
            Format(notification),
            [],
            cancellationToken
        );
    }

    public async Task<bool> ExistsAsync(
        WorkflowNotification notification,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.CiAlerts;
        var marker = Marker(notification.Id);
        return await reconciler.FindForumPostAsync(
            options.Value.GuildId,
            channelId,
            marker,
            notification.CreatedAt,
            cancellationToken
        )
            is not null;
    }

    public static string Format(WorkflowNotification notification)
    {
        var run = notification.Run;
        var title =
            notification.Kind == WorkflowNotificationKind.Failure
                ? "🔴 Échec GitHub Actions"
                : "🟢 GitHub Actions rétabli";
        var builder = new StringBuilder();
        builder.AppendLine($"**{title} · {Safe(run.Repository, 120)}**");
        builder.AppendLine($"Workflow : {Safe(run.WorkflowName, 150)} · {Safe(run.RefLabel, 150)}");
        builder.AppendLine(
            $"Run #{run.RunNumber}, tentative {run.Attempt} · SHA {Safe(run.HeadSha[..Math.Min(7, run.HeadSha.Length)], 7)}"
        );
        builder.AppendLine($"Statut : {run.Conclusion.ToValue()}");
        var marker = Marker(notification.Id);
        var footer = $"{run.Url}\n{marker}";
        if (
            notification.Kind == WorkflowNotificationKind.Failure
            && notification.FailedJobs.Count > 0
        )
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

    private static string Safe(string value, int maximum) => DiscordText.Sanitize(value, maximum);

    private static string Marker(Guid id) => $"[rustkins-ci:{id:N}]";
}
