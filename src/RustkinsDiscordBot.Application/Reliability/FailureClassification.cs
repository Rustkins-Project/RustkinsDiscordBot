namespace RustkinsDiscordBot.Application.Reliability;

public sealed record FailureClassification(
    string ErrorCode,
    bool Retryable,
    DateTimeOffset? RetryNotBefore = null
);
