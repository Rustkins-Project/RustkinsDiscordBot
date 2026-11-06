namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record ProjectActivity(
    string Id,
    string Profile,
    string Title,
    ActivityType Type,
    ActivityStatus Status,
    DateTimeOffset UpdatedAt
)
{
    public bool IsActive =>
        Status is ActivityStatus.InProgress or ActivityStatus.Blocked or ActivityStatus.Paused;
    public string Summary { get; init; } = "";
    public string Journal { get; init; } = "";
    public string Blockers { get; init; } = "";
    public string Result { get; init; } = "";
}
