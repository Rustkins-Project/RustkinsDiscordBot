namespace RustkinsDiscordBot.Application.Team.Configuration;

public sealed class TeamOptions
{
    public const string SectionName = "Team";

    public List<TeamMemberOptions> Users { get; set; } = [];
}
