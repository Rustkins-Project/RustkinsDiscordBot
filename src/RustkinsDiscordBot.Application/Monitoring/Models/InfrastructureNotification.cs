namespace RustkinsDiscordBot.Application.Monitoring.Models;

public sealed record InfrastructureNotification(
    Guid Id,
    InfrastructureNotificationKind Kind,
    string Subject,
    string Name,
    string Url,
    DateTimeOffset CreatedAt = default
);
