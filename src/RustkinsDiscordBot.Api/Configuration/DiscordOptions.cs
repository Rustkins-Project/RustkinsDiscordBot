namespace RustkinsDiscordBot.Api.Configuration;

public sealed class DiscordOptions
{
    public const string SectionName = "Discord";

    public string BotToken { get; set; } = "";
    public bool EnableGateway { get; set; } = true;
    public ulong GuildId { get; set; }
    public DiscordChannelOptions Channels { get; set; } = new();
}
