namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record ActivityDigest(
    DateOnly ReportDate,
    DateTimeOffset RecentSince,
    IReadOnlyList<ProjectActivity> Activities
);
