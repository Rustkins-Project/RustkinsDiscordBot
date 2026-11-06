using System.Text.Json;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Domain.PullRequests;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.Infrastructure.PullRequests;

public sealed class GitHubPullRequestSource(GitHubApiClient api) : IPullRequestSource
{
    public async Task<PullRequestSnapshot> GetAsync(
        PullRequestKey key,
        CancellationToken cancellationToken
    )
    {
        var path = GitHubApiClient.RepositoryPath(key.Repository);
        using var pr = await GetAsync($"{path}/pulls/{key.Number}", cancellationToken);
        var root = pr.RootElement;
        if (
            root.GetProperty("base").GetProperty("repo").GetProperty("id").GetInt64()
            != key.RepositoryId
        )
            throw new InvalidOperationException("GitHub repository identity changed.");
        var state =
            root.GetProperty("merged").GetBoolean() ? PullRequestState.Merged
            : root.GetProperty("state").GetString() == "closed" ? PullRequestState.Closed
            : root.GetProperty("draft").GetBoolean() ? PullRequestState.Draft
            : PullRequestState.Open;
        var reviewers = root.GetProperty("requested_reviewers")
            .EnumerateArray()
            .Select(item => item.GetProperty("login").GetString()!)
            .ToArray();
        var requestedTeams = root.TryGetProperty("requested_teams", out var teams)
            ? teams.EnumerateArray().Select(item => item.GetProperty("slug").GetString()!).ToArray()
            : [];
        var reviews = await GetPagesAsync($"{path}/pulls/{key.Number}/reviews", cancellationToken);
        var latest = reviews
            .Where(item =>
                item.GetProperty("user").ValueKind == JsonValueKind.Object
                && item.GetProperty("state").GetString()
                    is "APPROVED"
                        or "CHANGES_REQUESTED"
                        or "DISMISSED"
            )
            .GroupBy(
                item => item.GetProperty("user").GetProperty("login").GetString()!,
                StringComparer.OrdinalIgnoreCase
            )
            .Select(group =>
                group
                    .OrderByDescending(item =>
                        item.GetProperty("submitted_at").ValueKind == JsonValueKind.String
                            ? item.GetProperty("submitted_at").GetString()
                            : ""
                    )
                    .First()
            )
            .ToArray();
        var approvers = latest
            .Where(item => item.GetProperty("state").GetString() == "APPROVED")
            .Select(item => item.GetProperty("user").GetProperty("login").GetString()!)
            .ToArray();
        var changes = latest
            .Where(item => item.GetProperty("state").GetString() == "CHANGES_REQUESTED")
            .Select(item => item.GetProperty("user").GetProperty("login").GetString()!)
            .ToArray();
        var sha = root.GetProperty("head").GetProperty("sha").GetString()!;
        var runs = await GetCheckRunsAsync($"{path}/commits/{sha}/check-runs", cancellationToken);
        var checks =
            runs.Count == 0 ? "aucun"
            : runs.Any(item =>
                item.GetProperty("conclusion").GetString()
                    is "failure"
                        or "timed_out"
                        or "cancelled"
                        or "action_required"
            )
                ? "failed"
            : runs.Any(item => item.GetProperty("status").GetString() != "completed") ? "pending"
            : "success";
        return new PullRequestSnapshot(
            key.RepositoryId,
            key.Repository,
            key.Number,
            root.GetProperty("title").GetString()!,
            root.GetProperty("user").GetProperty("login").GetString()!,
            root.GetProperty("body").GetString(),
            root.GetProperty("html_url").GetString()!,
            root.GetProperty("head").GetProperty("ref").GetString()!,
            root.GetProperty("base").GetProperty("ref").GetString()!,
            sha,
            state,
            root.GetProperty("created_at").GetDateTimeOffset(),
            reviewers,
            requestedTeams,
            root.GetProperty("comments").GetInt32()
                + root.GetProperty("review_comments").GetInt32(),
            reviews.Count,
            approvers,
            changes,
            checks
        );
    }

    private async Task<List<JsonElement>> GetPagesAsync(
        string path,
        CancellationToken cancellationToken
    )
    {
        var results = new List<JsonElement>();
        const int maximumPages = 20;
        for (var page = 1; page <= maximumPages; page++)
        {
            using var response = await GetAsync(
                $"{path}?per_page=100&page={page}",
                cancellationToken
            );
            var items = response.RootElement.EnumerateArray().ToArray();
            results.AddRange(items.Select(item => item.Clone()));
            if (items.Length < 100)
                return results;
        }
        using var overflow = await GetAsync(
            $"{path}?per_page=1&page={maximumPages * 100 + 1}",
            cancellationToken
        );
        if (overflow.RootElement.GetArrayLength() > 0)
            throw new InvalidOperationException(
                $"GitHub review history exceeds the supported {maximumPages * 100} events."
            );
        return results;
    }

    private async Task<List<JsonElement>> GetCheckRunsAsync(
        string path,
        CancellationToken cancellationToken
    )
    {
        var results = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            using var response = await GetAsync(
                $"{path}?per_page=100&page={page}",
                cancellationToken
            );
            var items = response.RootElement.GetProperty("check_runs").EnumerateArray().ToArray();
            results.AddRange(items.Select(item => item.Clone()));
            if (
                items.Length < 100
                || results.Count >= response.RootElement.GetProperty("total_count").GetInt32()
            )
                return results;
        }
    }

    private Task<JsonDocument> GetAsync(string path, CancellationToken cancellationToken) =>
        api.GetAsync(path, cancellationToken);
}
