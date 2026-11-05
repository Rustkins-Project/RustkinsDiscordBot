using System.Net;
using System.Text;
using RustkinsDiscordBot.Application.Reliability;
using RustkinsDiscordBot.Infrastructure.GitHub;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class GitHubApiClientRateLimitTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ForbiddenPrimaryRateLimit_PreservesResetDeadline()
    {
        var resetAt = Now.AddMinutes(7);
        using var response = JsonError(HttpStatusCode.Forbidden, "API rate limit exceeded");
        response.Headers.Add("X-RateLimit-Remaining", "0");
        response.Headers.Add("X-RateLimit-Reset", resetAt.ToUnixTimeSeconds().ToString());

        var exception = await SendAsync(response);

        Assert.True(exception.IsRateLimited);
        Assert.Equal(resetAt, exception.RetryNotBefore);
    }

    [Fact]
    public async Task ForbiddenPermissionError_DoesNotBecomeRateLimit()
    {
        using var response = JsonError(
            HttpStatusCode.Forbidden,
            "Resource not accessible by integration"
        );
        response.Headers.Add("X-RateLimit-Remaining", "4999");
        response.Headers.Add("X-RateLimit-Reset", Now.AddHours(1).ToUnixTimeSeconds().ToString());

        var exception = await SendAsync(response);

        Assert.False(exception.IsRateLimited);
        Assert.Null(exception.RetryNotBefore);
    }

    private static async Task<ExternalRequestException> SendAsync(HttpResponseMessage response)
    {
        using var client = new HttpClient(new SingleResponseHandler(response))
        {
            BaseAddress = new Uri("https://api.github.com/"),
        };
        var api = new GitHubApiClient(
            client,
            new StaticTokenProvider(),
            new FixedTimeProvider(Now)
        );
        return await Assert.ThrowsAsync<ExternalRequestException>(() =>
            api.GetAsync("rate_limit", default)
        );
    }

    private static HttpResponseMessage JsonError(HttpStatusCode status, string message) =>
        new(status)
        {
            Content = new StringContent(
                $"{{\"message\":\"{message}\"}}",
                Encoding.UTF8,
                "application/json"
            ),
        };

    private sealed class StaticTokenProvider : IGitHubInstallationTokenProvider
    {
        public Task<string> GetTokenAsync(CancellationToken cancellationToken) =>
            Task.FromResult("token");
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SingleResponseHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(response);
    }
}
