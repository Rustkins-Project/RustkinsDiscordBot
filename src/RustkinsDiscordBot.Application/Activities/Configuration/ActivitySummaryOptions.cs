namespace RustkinsDiscordBot.Application.Activities.Configuration;

public sealed class ActivitySummaryOptions
{
    public const string SectionName = "ActivitySummary";

    public bool Enabled { get; set; } = true;
    public string Provider { get; set; } = "ollama";
    public int MaxInputCharacters { get; set; } = 16_000;
    public OllamaSummaryOptions Ollama { get; set; } = new();
}

public sealed class OllamaSummaryOptions
{
    public string BaseAddress { get; set; } = "http://localhost:11434/";
    public string Model { get; set; } = "qwen3:4b";
    public int TimeoutSeconds { get; set; } = 360;
    public int MaxOutputTokens { get; set; } = 1_200;
}
