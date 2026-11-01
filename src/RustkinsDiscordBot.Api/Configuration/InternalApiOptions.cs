namespace RustkinsDiscordBot.Api.Configuration;

public sealed class InternalApiOptions
{
    public const string SectionName = "InternalApi";

    public string ServiceToken { get; set; } = "";
}
