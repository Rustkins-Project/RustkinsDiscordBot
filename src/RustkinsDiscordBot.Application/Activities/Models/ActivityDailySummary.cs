namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record ActivityDailySummary(
    DateOnly ActivityDate,
    string Overview,
    IReadOnlyList<ActivityMemberSummary> Members,
    DateTimeOffset? PeriodStart = null,
    DateTimeOffset? PeriodEnd = null
);

public sealed record ActivityMemberSummary(
    string Profile,
    string Completed,
    string InProgress,
    string Blockers,
    string Attention
);
