using System.Net;

namespace RustkinsDiscordBot.Application.Reliability;

public sealed class ExternalRequestException(
    string provider,
    HttpStatusCode statusCode,
    DateTimeOffset? retryNotBefore = null,
    bool isRateLimited = false
) : Exception($"{provider} returned HTTP {(int)statusCode}.")
{
    public string Provider { get; } = provider;
    public HttpStatusCode StatusCode { get; } = statusCode;
    public DateTimeOffset? RetryNotBefore { get; } = retryNotBefore;
    public bool IsRateLimited { get; } = isRateLimited;
}
