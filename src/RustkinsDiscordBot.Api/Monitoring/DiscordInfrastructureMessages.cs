using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.Monitoring;

using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.Api.Monitoring;

public sealed class DiscordInfrastructureMessages(
    RestClient client,
    IOptions<DiscordOptions> options
) : IInfrastructureMessages
{
    public async Task<bool> ExistsAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.Infrastructure;
        var bot = await client.GetCurrentUserAsync(cancellationToken: cancellationToken);
        await foreach (var message in client.GetMessagesAsync(channelId))
            if (
                message.Author.Id == bot.Id
                && message.Content.EndsWith(Marker(notification.Id), StringComparison.Ordinal)
            )
                return true;
        return false;
    }

    public async Task SendAsync(
        InfrastructureNotification notification,
        CancellationToken cancellationToken
    )
    {
        if (await ExistsAsync(notification, cancellationToken))
            return;
        await client.SendMessageAsync(
            options.Value.Channels.Infrastructure,
            new MessageProperties()
                .WithContent(Format(notification))
                .WithAllowedMentions(AllowedMentionsProperties.None),
            cancellationToken: cancellationToken
        );
    }

    public static string Format(InfrastructureNotification notification)
    {
        var title = notification.Kind switch
        {
            "runner-offline" => "🔴 Runner GitHub Actions hors ligne",
            "runner-online" => "🟢 Runner GitHub Actions rétabli",
            "job-queued" => "🟠 Job GitHub Actions en attente prolongée",
            "job-resolved" => "🟢 Job GitHub Actions débloqué",
            _ => throw new ArgumentOutOfRangeException(nameof(notification)),
        };
        var subject = Safe(notification.Subject, 150);
        var name = Safe(notification.Name, 200);
        return $"**{title}**\n{subject}\n{name}\n{notification.Url}\n{Marker(notification.Id)}";
    }

    private static string Safe(string value, int maximum) =>
        (value.Length > maximum ? value[..maximum] + "…" : value)
            .Replace("@", "@​", StringComparison.Ordinal)
            .Replace("`", "\u200b`", StringComparison.Ordinal);

    private static string Marker(Guid id) => $"[rustkins-infra:{id:N}]";
}
