namespace RustkinsDiscordBot.Api.Configuration;

public sealed class TeamMemberOptions
{
    public ulong DiscordId { get; set; }
    public string GitHubLogin { get; set; } = "";
}
