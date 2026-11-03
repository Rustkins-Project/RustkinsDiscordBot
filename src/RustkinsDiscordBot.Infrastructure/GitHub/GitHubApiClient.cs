using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.Reliability;

namespace RustkinsDiscordBot.Infrastructure.GitHub;

public sealed class GitHubApiClient(
    HttpClient client,
    IOptions<GitHubOptions> options,
    TimeProvider? timeProvider = null
)
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private string? _token;
    private DateTimeOffset _expiresAt;
    private readonly SemaphoreSlim _refresh = new(1, 1);

    public async Task<JsonDocument> GetAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await TokenAsync(cancellationToken)
        );
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await client.SendAsync(request, cancellationToken);
        EnsureSuccess(response);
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

    private async Task<string> TokenAsync(CancellationToken cancellationToken)
    {
        if (_token is not null && _timeProvider.GetUtcNow() < _expiresAt.AddMinutes(-2))
            return _token;
        await _refresh.WaitAsync(cancellationToken);
        try
        {
            if (_token is not null && _timeProvider.GetUtcNow() < _expiresAt.AddMinutes(-2))
                return _token;
            var config = options.Value;
            using var rsa = RSA.Create();
            rsa.ImportFromPem(
                await File.ReadAllTextAsync(config.PrivateKeyPath, cancellationToken)
            );
            var now = _timeProvider.GetUtcNow();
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
            EnsureSuccess(response);
            using var json = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken
            );
            _token = json.RootElement.GetProperty("token").GetString()!;
            _expiresAt = json.RootElement.GetProperty("expires_at").GetDateTimeOffset();
            return _token;
        }
        finally
        {
            _refresh.Release();
        }
    }

    private static string Encode(string value) =>
        Convert
            .ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;
        var now = _timeProvider.GetUtcNow();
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
