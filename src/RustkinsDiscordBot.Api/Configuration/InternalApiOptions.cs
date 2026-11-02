namespace RustkinsDiscordBot.Api.Configuration;

public sealed class InternalApiOptions
{
    public const string SectionName = "InternalApi";

    public string ServiceToken { get; set; } = "";
    public List<AiClientOptions> Clients { get; set; } = [];
    public int MaxQuestionsPerHour { get; set; } = 20;
}
