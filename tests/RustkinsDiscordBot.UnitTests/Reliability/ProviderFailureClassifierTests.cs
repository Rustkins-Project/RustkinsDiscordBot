using System.Net;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Reliability;
using RustkinsDiscordBot.Application.Reliability;

namespace RustkinsDiscordBot.UnitTests;

public sealed class ProviderFailureClassifierTests
{
    [Fact]
    public void DiscordForbidden_IsDeterministic()
    {
        var exception = new RestException(
            HttpStatusCode.Forbidden,
            "Forbidden",
            new RestError(50013, "Missing Permissions", null)
        );

        var failure = ProviderFailureClassifier.Classify(exception);

        Assert.Equal("discord_http_403", failure.ErrorCode);
        Assert.False(failure.Retryable);
        Assert.Null(failure.RetryNotBefore);
    }

    [Fact]
    public void GitHubRateLimit_IsTransientAndPreservesRetryAfter()
    {
        var retryAt = DateTimeOffset.UtcNow.AddMinutes(7);

        var failure = ProviderFailureClassifier.Classify(
            new ExternalRequestException("github", HttpStatusCode.TooManyRequests, retryAt)
        );

        Assert.Equal("github_http_429", failure.ErrorCode);
        Assert.True(failure.Retryable);
        Assert.Equal(retryAt, failure.RetryNotBefore);
    }

    [Fact]
    public void GitHubRateLimitedForbidden_IsTransient()
    {
        var retryAt = DateTimeOffset.UtcNow.AddMinutes(7);

        var failure = ProviderFailureClassifier.Classify(
            new ExternalRequestException(
                "github",
                HttpStatusCode.Forbidden,
                retryAt,
                isRateLimited: true
            )
        );

        Assert.Equal("github_http_403", failure.ErrorCode);
        Assert.True(failure.Retryable);
        Assert.Equal(retryAt, failure.RetryNotBefore);
    }

    [Fact]
    public void NetworkFailure_IsTransientWithStableCode()
    {
        var failure = ProviderFailureClassifier.Classify(new HttpRequestException("offline"));

        Assert.Equal("network_error", failure.ErrorCode);
        Assert.True(failure.Retryable);
    }
}
