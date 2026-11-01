using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.Infrastructure.PullRequests;

public sealed class GitHubPullRequestSource(HttpClient client, IOptions<GitHubOptions> options)
    : IPullRequestSource
{
    private string? _token;
    private DateTimeOffset _expiresAt;

    public async Task<PullRequestSnapshot> GetAsync(
        PullRequestKey key,
        CancellationToken cancellationToken
    )
    {
        var repository = key.Repository.Split('/');
        if (repository.Length != 2 || repository.Any(part => !IsSafe(part)))
            throw new ArgumentException("Invalid repository name.", nameof(key));
        var path = $"repos/{repository[0]}/{repository[1]}";
        using var pr = await GetAsync($"{path}/pulls/{key.Number}", cancellationToken);
        var root = pr.RootElement;
        if (
            root.GetProperty("base").GetProperty("repo").GetProperty("id").GetInt64()
            != key.RepositoryId
        )
            throw new InvalidOperationException("GitHub repository identity changed.");
        var state =
            root.GetProperty("merged").GetBoolean() ? "merged"
            : root.GetProperty("state").GetString() == "closed" ? "closed"
            : root.GetProperty("draft").GetBoolean() ? "draft"
            : "open";
        var reviewers = root.GetProperty("requested_reviewers")
            .EnumerateArray()
            .Select(item => item.GetProperty("login").GetString()!)
            .ToArray();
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
        for (var page = 1; page <= 20; page++)
        {
            using var response = await GetAsync(
                $"{path}?per_page=100&page={page}",
                cancellationToken
            );
            var items = response.RootElement.EnumerateArray().ToArray();
            results.AddRange(items.Select(item => item.Clone()));
            if (items.Length < 100)
                break;
        }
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

    private async Task<JsonDocument> GetAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await TokenAsync(cancellationToken)
        );
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (
            await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken
            )
        );
    }

    private async Task<string> TokenAsync(CancellationToken cancellationToken)
    {
        if (_token is not null && DateTimeOffset.UtcNow < _expiresAt.AddMinutes(-2))
            return _token;
        var config = options.Value;
        using var rsa = RSA.Create();
        rsa.ImportFromPem(await File.ReadAllTextAsync(config.PrivateKeyPath, cancellationToken));
        var now = DateTimeOffset.UtcNow;
        var header = Encode("{\"alg\":\"RS256\",\"typ\":\"JWT\"}");
        var payload = Encode(
            JsonSerializer.Serialize(
                new
                {
                    iat = now.AddSeconds(-60).ToUnixTimeSeconds(),
                    exp = now.AddMinutes(9).ToUnixTimeSeconds(),
                    iss = config.AppId.ToString(),
                }
            )
        );
        var body = $"{header}.{payload}";
        var signature = Convert
            .ToBase64String(
                rsa.SignData(
                    Encoding.ASCII.GetBytes(body),
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1
                )
            )
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"app/installations/{config.InstallationId}/access_tokens"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            $"{body}.{signature}"
        );
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken
        );
        _token = json.RootElement.GetProperty("token").GetString()!;
        _expiresAt = json.RootElement.GetProperty("expires_at").GetDateTimeOffset();
        return _token;
    }

    private static string Encode(string value) =>
        Convert
            .ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static bool IsSafe(string value) =>
        value.Length > 0
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'
        );
}
