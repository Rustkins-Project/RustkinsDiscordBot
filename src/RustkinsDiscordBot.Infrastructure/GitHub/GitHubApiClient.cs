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
        await EnsureSuccessAsync(response, _timeProvider.GetUtcNow(), cancellationToken);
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

    internal static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (response.IsSuccessStatusCode)
            return;
        var retryNotBefore = response.Headers.RetryAfter?.Date;
        if (response.Headers.RetryAfter?.Delta is { } delta)
            retryNotBefore = now.Add(delta);
        var remainingIsZero =
            response.Headers.TryGetValues("X-RateLimit-Remaining", out var remainingValues)
            && remainingValues.Contains("0", StringComparer.Ordinal);
        var errorMessage = await ReadErrorMessageAsync(response, cancellationToken);
        var isRateLimited =
            response.StatusCode == System.Net.HttpStatusCode.TooManyRequests
            || (
                response.StatusCode == System.Net.HttpStatusCode.Forbidden
                && (
                    retryNotBefore is not null
                    || remainingIsZero
                    || errorMessage?.Contains("rate limit", StringComparison.OrdinalIgnoreCase)
                        == true
                    || errorMessage?.Contains("abuse detection", StringComparison.OrdinalIgnoreCase)
                        == true
                )
            );
        if (isRateLimited && TryGetRateLimitReset(response, out var resetAt))
        {
            if (retryNotBefore is null || resetAt > retryNotBefore)
                retryNotBefore = resetAt;
        }
        if (isRateLimited && retryNotBefore is null)
            retryNotBefore = now.AddMinutes(1);
        throw new ExternalRequestException(
            "github",
            response.StatusCode,
            retryNotBefore,
            isRateLimited
        );
    }

    private static bool TryGetRateLimitReset(
        HttpResponseMessage response,
        out DateTimeOffset resetAt
    )
    {
        if (
            response.Headers.TryGetValues("X-RateLimit-Reset", out var values)
            && long.TryParse(values.FirstOrDefault(), out var reset)
        )
        {
            resetAt = DateTimeOffset.FromUnixTimeSeconds(reset);
            return true;
        }
        resetAt = default;
        return false;
    }

    private static async Task<string?> ReadErrorMessageAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        try
        {
            using var json = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken)
            );
            return json.RootElement.TryGetProperty("message", out var message)
                ? message.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
