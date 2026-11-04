using System.Text;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.Activities.Configuration;
using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.Infrastructure.Activities;

public sealed class GitHubProjectActivitySource(
    GitHubApiClient api,
    IOptions<ActivityDigestOptions> options
) : IProjectActivitySource
{
    public async Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken)
    {
        var configuration = options.Value;
        var repositoryPath = GitHubApiClient.RepositoryPath(configuration.Repository);
        using var tree = await api.GetAsync(
            $"{repositoryPath}/git/trees/{Uri.EscapeDataString(configuration.Branch)}?recursive=1",
            cancellationToken
        );
        var root = tree.RootElement;
        if (root.TryGetProperty("truncated", out var truncated) && truncated.GetBoolean())
            throw new InvalidOperationException("GitHub returned a truncated activity tree.");

        var blobs = root.GetProperty("tree")
            .EnumerateArray()
            .Where(item => item.GetProperty("type").GetString() == "blob")
            .Select(item => new
            {
                Path = item.GetProperty("path").GetString()!,
                Sha = item.GetProperty("sha").GetString()!,
            })
            .Where(item =>
                item.Path.StartsWith("activities/", StringComparison.Ordinal)
                && item.Path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            )
            .OrderBy(item => item.Path, StringComparer.Ordinal)
            .ToArray();

        var activities = new List<ProjectActivity>(blobs.Length);
        foreach (var blob in blobs)
        {
            using var content = await api.GetAsync(
                $"{repositoryPath}/git/blobs/{Uri.EscapeDataString(blob.Sha)}",
                cancellationToken
            );
            var contentRoot = content.RootElement;
            if (contentRoot.GetProperty("encoding").GetString() != "base64")
                throw new InvalidOperationException(
                    $"GitHub returned an unsupported encoding for '{blob.Path}'."
                );
            var encoded = contentRoot.GetProperty("content").GetString()!;
            string markdown;
            try
            {
                markdown = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
            }
            catch (FormatException exception)
            {
                throw new InvalidOperationException(
                    $"GitHub returned invalid base64 for '{blob.Path}'.",
                    exception
                );
            }
            var activity = ActivityFrontmatterParser.Parse(markdown, blob.Path);
            ValidatePath(activity, blob.Path);
            activities.Add(activity);
        }
        return activities;
    }

    private static void ValidatePath(ProjectActivity activity, string path)
    {
        var parts = path.Split('/');
        if (
            parts.Length != 5
            || parts[0] != "activities"
            || parts[1].Length != 4
            || !int.TryParse(parts[1], out _)
            || !int.TryParse(parts[2], out var month)
            || month is < 1 or > 12
            || parts[3] != activity.Profile
            || parts[4] != $"{activity.Id}.md"
        )
            throw new InvalidOperationException(
                $"Activity '{path}' does not match its id or profile frontmatter."
            );
    }
}
