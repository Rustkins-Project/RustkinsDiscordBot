namespace RustkinsDiscordBot.Infrastructure.GitHub;

public interface IGitHubInstallationTokenProvider
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
}
