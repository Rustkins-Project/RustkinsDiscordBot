using System.Net.Http.Headers;
using System.Text.Json;
using RustkinsDiscordBot.Application.Reliability;

namespace RustkinsDiscordBot.Infrastructure.GitHub;

public sealed class GitHubApiClient(
    HttpClient client,
    IGitHubInstallationTokenProvider tokens,
    TimeProvider? timeProvider = null
)
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<JsonDocument> GetAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await tokens.GetTokenAsync(cancellationToken)
        );
        AddGitHubHeaders(request);
        using var response = await client.SendAsync(request, cancellationToken);
        EnsureSuccess(response, _timeProvider.GetUtcNow());
        return await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken
        );
    }

    public static string RepositoryPath(string repository)
    {
        var parts = repository.Split('/');
        if (
            parts.Length != 2
            || parts.Any(part =>
                part.Length == 0
                || part.Any(character =>
                    !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_' or '.')
                )
            )
        )
            throw new ArgumentException("Invalid repository name.", nameof(repository));
        return $"repos/{parts[0]}/{parts[1]}";
    }

    internal static void AddGitHubHeaders(HttpRequestMessage request)
    {
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
    }

    internal static void EnsureSuccess(HttpResponseMessage response, DateTimeOffset now)
    {
        if (response.IsSuccessStatusCode)
            return;
        var retryNotBefore = response.Headers.RetryAfter?.Date;
        if (response.Headers.RetryAfter?.Delta is { } delta)
            retryNotBefore = now.Add(delta);
        if (
            response.Headers.TryGetValues("X-RateLimit-Reset", out var values)
            && long.TryParse(values.FirstOrDefault(), out var reset)
        )
        {
            var resetAt = DateTimeOffset.FromUnixTimeSeconds(reset);
            if (retryNotBefore is null || resetAt > retryNotBefore)
                retryNotBefore = resetAt;
        }
        throw new ExternalRequestException("github", response.StatusCode, retryNotBefore);
    }
}
