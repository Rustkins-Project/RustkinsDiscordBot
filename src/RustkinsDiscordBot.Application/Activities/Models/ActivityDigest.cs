namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record ActivityDigest(
    DateOnly ReportDate,
    DateTimeOffset RecentSince,
    DateTimeOffset MarkerSince,
    IReadOnlyList<ProjectActivity> Activities,
    DateTimeOffset? RecentUntil = null,
    IReadOnlyList<string>? Profiles = null
);
