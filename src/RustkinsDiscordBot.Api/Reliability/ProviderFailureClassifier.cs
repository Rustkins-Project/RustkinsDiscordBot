using System.Data.Common;
using System.Net;
using NetCord.Rest;
using RustkinsDiscordBot.Application.Reliability;

namespace RustkinsDiscordBot.Api.Reliability;

public static class ProviderFailureClassifier
{
    public static FailureClassification Classify(Exception exception) =>
        exception switch
        {
            ExternalRequestException external => FromStatus(
                external.Provider,
                external.StatusCode,
                external.RetryNotBefore
            ),
            RestException discord => FromStatus("discord", discord.StatusCode, null),
            HttpRequestException { StatusCode: { } status } => FromStatus("http", status, null),
            HttpRequestException => new("network_error", true),
            TimeoutException or TaskCanceledException or OperationCanceledException => new(
                "timeout",
                true
            ),
            DbException => new("storage_error", true),
            IOException => new("io_error", true),
            System.Text.Json.JsonException => new("invalid_provider_payload", false),
            ArgumentException => new("invalid_operation", false),
            InvalidOperationException => new("invalid_operation", false),
            _ => new("unexpected_error", false),
        };

    private static FailureClassification FromStatus(
        string provider,
        HttpStatusCode status,
        DateTimeOffset? retryNotBefore
    )
    {
        var numeric = (int)status;
        var retryable =
            status is HttpStatusCode.RequestTimeout || numeric is 425 or 429 || numeric >= 500;
        return new FailureClassification(
            $"{provider}_http_{numeric}",
            retryable,
            retryable ? retryNotBefore : null
        );
    }
}
