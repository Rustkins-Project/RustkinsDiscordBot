namespace RustkinsDiscordBot.Application.Operations;

public sealed record DurableQueueStatus(
    string Name,
    int Pending,
    int Failed,
    DateTimeOffset? OldestPendingAt,
    DateTimeOffset? LastSucceededAt,
    DateTimeOffset? LastAttemptedAt = null,
    string? LastError = null
);
