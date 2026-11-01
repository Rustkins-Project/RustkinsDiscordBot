namespace RustkinsDiscordBot.Infrastructure.PullRequests;

public sealed class GitHubOptions
{
    public const string SectionName = "GitHub";
    public long AppId { get; set; }
    public long InstallationId { get; set; }
    public string PrivateKeyPath { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    public List<string> AllowedRepositories { get; set; } = [];
}
