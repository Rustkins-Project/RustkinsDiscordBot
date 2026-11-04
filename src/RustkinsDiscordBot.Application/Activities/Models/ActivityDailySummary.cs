namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record ActivityDailySummary(
    string Overview,
    IReadOnlyList<string> Completed,
    IReadOnlyList<string> InProgress,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Attention
);
