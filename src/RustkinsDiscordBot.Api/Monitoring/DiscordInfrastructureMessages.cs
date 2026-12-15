using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Application.Discord;
using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.Api.Monitoring;

public sealed class DiscordInfrastructureMessages(
    IDiscordRestClient client,
    DiscordMessageReconciler reconciler,
    IOptions<DiscordOptions> options
) : IInfrastructureMessages
{
    public async Task<bool> ExistsAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.Infrastructure;
        return await reconciler.FindForumPostAsync(
            options.Value.GuildId,
            channelId,
            Marker(notification.Id),
            notification.CreatedAt,
            cancellationToken
        )
            is not null;
    }

    public async Task SendAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    )
    {
        if (await ExistsAsync(notification, cancellationToken))
            return;
        var marker = Marker(notification.Id);
        await client.CreateForumPostAsync(
            options.Value.Channels.Infrastructure,
            ForumPostName.WithMarker($"Infrastructure · {notification.Name}", marker),
            Format(notification),
            [],
            cancellationToken
        );
    }

    public static string Format(InfrastructureNotification notification)
    {
        var title = notification.Kind switch
        {
            InfrastructureNotificationKind.RunnerOffline => "🔴 Runner GitHub Actions hors ligne",
            InfrastructureNotificationKind.RunnerOnline => "🟢 Runner GitHub Actions rétabli",
            InfrastructureNotificationKind.JobQueued =>
                "🟠 Job GitHub Actions en attente prolongée",
            InfrastructureNotificationKind.JobResolved => "🟢 Job GitHub Actions débloqué",
            _ => throw new ArgumentOutOfRangeException(nameof(notification)),
        };
        var subject = Safe(notification.Subject, 150);
        var name = Safe(notification.Name, 200);
        return $"**{title}**\n{subject}\n{name}\n{notification.Url}\n{Marker(notification.Id)}";
    }

    private static string Safe(string value, int maximum) => DiscordText.Sanitize(value, maximum);

    private static string Marker(Guid id) => $"[rustkins-infra:{id:N}]";
}
