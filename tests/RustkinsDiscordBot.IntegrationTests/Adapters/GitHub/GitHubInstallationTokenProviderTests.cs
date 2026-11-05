using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class GitHubInstallationTokenProviderTests
{
    [Fact]
    public async Task MultipleClientsShareOneRefreshAndDoNotRereadPemWhileTokenIsValid()
    {
        var keyPath = Path.Combine(Path.GetTempPath(), $"rustkins-token-{Guid.NewGuid():N}.pem");
        using var rsa = RSA.Create(2048);
        await File.WriteAllTextAsync(keyPath, rsa.ExportRSAPrivateKeyPem());
        try
        {
            using var handler = new TokenHandler();
            using var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.github.com/"),
            };
            var provider = new GitHubInstallationTokenProvider(
                httpClient,
                Options.Create(
                    new GitHubOptions
                    {
                        AppId = 1,
                        InstallationId = 2,
                        PrivateKeyPath = keyPath,
                    }
                )
            );
            var first = new GitHubApiClient(httpClient, provider);
            var second = new GitHubApiClient(httpClient, provider);

            var documents = await Task.WhenAll(
                first.GetAsync("rate_limit", default),
                second.GetAsync("rate_limit", default)
            );
            foreach (var document in documents)
                document.Dispose();
            Assert.Equal(1, handler.TokenRequests);

            File.Delete(keyPath);
            using var third = await new GitHubApiClient(httpClient, provider).GetAsync(
                "rate_limit",
                default
            );
            Assert.Equal(1, handler.TokenRequests);
        }
        finally
        {
            File.Delete(keyPath);
        }
    }

    private sealed class TokenHandler : HttpMessageHandler
    {
        private int _tokenRequests;

        public int TokenRequests => _tokenRequests;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (
                request.RequestUri!.AbsolutePath.Contains("access_tokens", StringComparison.Ordinal)
            )
            {
                Interlocked.Increment(ref _tokenRequests);
                await Task.Delay(25, cancellationToken);
                return Json(
                    "{\"token\":\"installation-token\",\"expires_at\":\"2030-01-01T00:00:00Z\"}"
                );
            }
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("installation-token", request.Headers.Authorization?.Parameter);
            return Json("{}");
        }

        private static HttpResponseMessage Json(string content) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(content, Encoding.UTF8, "application/json"),
            };
    }
}
