namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record ProjectActivity(
    string Id,
    string Profile,
    string Title,
    string Type,
    string Status,
    DateTimeOffset UpdatedAt
)
{
    public bool IsActive => Status is "in_progress" or "blocked" or "paused";
    public string Summary { get; init; } = "";
    public string Journal { get; init; } = "";
    public string Blockers { get; init; } = "";
    public string Result { get; init; } = "";
}
