using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace RustkinsDiscordBot.Infrastructure.GitHub;

public sealed class GitHubInstallationTokenProvider : IGitHubInstallationTokenProvider
{
    public const string HttpClientName = "GitHubInstallationToken";

    private readonly Func<HttpClient> _createClient;
    private readonly IOptions<GitHubOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly bool _disposeClients;
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;

    public GitHubInstallationTokenProvider(
        IHttpClientFactory clientFactory,
        IOptions<GitHubOptions> options,
        TimeProvider timeProvider
    )
        : this(() => clientFactory.CreateClient(HttpClientName), options, timeProvider, true) { }

    public GitHubInstallationTokenProvider(
        HttpClient client,
        IOptions<GitHubOptions> options,
        TimeProvider? timeProvider = null
    )
        : this(() => client, options, timeProvider ?? TimeProvider.System, false) { }

    private GitHubInstallationTokenProvider(
        Func<HttpClient> createClient,
        IOptions<GitHubOptions> options,
        TimeProvider timeProvider,
        bool disposeClients
    )
    {
        _createClient = createClient;
        _options = options;
        _timeProvider = timeProvider;
        _disposeClients = disposeClients;
    }

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (IsCurrent())
            return _token!;
        await _refresh.WaitAsync(cancellationToken);
        try
        {
            if (IsCurrent())
                return _token!;
            var config = _options.Value;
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
            GitHubApiClient.AddGitHubHeaders(request);
            var client = _createClient();
            try
            {
                using var response = await client.SendAsync(request, cancellationToken);
                await GitHubApiClient.EnsureSuccessAsync(
                    response,
                    _timeProvider.GetUtcNow(),
                    cancellationToken
                );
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
                if (_disposeClients)
                    client.Dispose();
            }
        }
        finally
        {
            _refresh.Release();
        }
    }

    private bool IsCurrent() =>
        _token is not null && _timeProvider.GetUtcNow() < _expiresAt.AddMinutes(-2);

    private static string Encode(string value) =>
        Convert
            .ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
