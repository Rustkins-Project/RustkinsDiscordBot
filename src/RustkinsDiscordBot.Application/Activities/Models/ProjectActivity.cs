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
}
