namespace RustkinsDiscordBot.Api.Configuration;

public sealed class DiscordChannelOptions
{
    public ulong PullRequests { get; set; }
    public ulong AgentQuestions { get; set; }
    public ulong CiAlerts { get; set; }
    public ulong Infrastructure { get; set; }
    public ulong Activities { get; set; }
}
