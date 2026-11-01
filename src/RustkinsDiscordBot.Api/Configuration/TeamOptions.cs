namespace RustkinsDiscordBot.Api.Configuration;

public sealed class TeamOptions
{
    public const string SectionName = "Team";

    public List<TeamMemberOptions> Users { get; set; } = [];
}

public sealed class TeamMemberOptions
{
    public ulong DiscordId { get; set; }
    public string GitHubLogin { get; set; } = "";
}
