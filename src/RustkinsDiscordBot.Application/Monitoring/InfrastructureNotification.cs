namespace RustkinsDiscordBot.Application.Monitoring;

public sealed record InfrastructureNotification(
    Guid Id,
    string Kind,
    string Subject,
    string Name,
    string Url
);
