using RustkinsDiscordBot.Domain;

namespace RustkinsDiscordBot.Application;

public sealed record TeamMemberInput(ulong DiscordId, string GitHubLogin);

public sealed class TeamDirectory
{
    private readonly Dictionary<string, ulong> _byGitHubLogin;
    private readonly HashSet<ulong> _discordIds;

    public int Count => _discordIds.Count;

    public TeamDirectory(IEnumerable<TeamMemberInput> members)
    {
        var configured = members.ToArray();
        if (configured.Length != 3)
            throw new ArgumentException("The team must contain three developers.", nameof(members));

        _byGitHubLogin = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        _discordIds = [];
        foreach (var input in configured)
        {
            var member = new TeamMember(input.DiscordId, input.GitHubLogin);
            if (member.DiscordId == 0 || string.IsNullOrWhiteSpace(member.GitHubLogin))
                throw new ArgumentException(
                    "Each team member needs a Discord ID and GitHub login.",
                    nameof(members)
                );
            if (
                !_discordIds.Add(member.DiscordId)
                || !_byGitHubLogin.TryAdd(member.GitHubLogin, member.DiscordId)
            )
                throw new ArgumentException("Team identities must be unique.", nameof(members));
        }
    }

    public bool CanValidateAnswer(ulong discordId) => _discordIds.Contains(discordId);

    public ulong? FindDiscordId(string githubLogin) =>
        _byGitHubLogin.TryGetValue(githubLogin, out var discordId) ? discordId : null;
}
