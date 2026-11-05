namespace RustkinsDiscordBot.IntegrationTests;

internal sealed record ProblemResponse(
    string ErrorCode,
    IReadOnlyDictionary<string, string[]>? Errors = null
);
