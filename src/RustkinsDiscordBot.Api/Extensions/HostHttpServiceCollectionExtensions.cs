using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Http;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostHttpServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotHttp(this IServiceCollection services)
    {
        services
            .AddControllers()
            .ConfigureApiBehaviorOptions(options =>
            {
                options.InvalidModelStateResponseFactory = context =>
                {
                    var errors = context
                        .ModelState.Where(entry => entry.Value?.Errors.Count > 0)
                        .ToDictionary(
                            entry => ToJsonFieldName(entry.Key),
                            entry =>
                                entry
                                    .Value!.Errors.Select(error =>
                                        string.IsNullOrWhiteSpace(error.ErrorMessage)
                                            ? "The value is invalid."
                                            : error.ErrorMessage
                                    )
                                    .ToArray(),
                            StringComparer.Ordinal
                        );
                    var problem = ApiProblem.Create(
                        context.HttpContext,
                        StatusCodes.Status422UnprocessableEntity,
                        "Invalid request payload",
                        "invalid_question",
                        errors
                    );
                    return new ObjectResult(problem)
                    {
                        StatusCode = StatusCodes.Status422UnprocessableEntity,
                    };
                };
            });
        services.AddOpenApi();
        services.AddProblemDetails();
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(
                "QuestionCreation",
                context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = context
                                .RequestServices.GetRequiredService<IOptions<InternalApiOptions>>()
                                .Value.MaxQuestionsPerHour,
                            Window = TimeSpan.FromHours(1),
                            QueueLimit = 0,
                            AutoReplenishment = true,
                        }
                    )
            );
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    var retryAfterSeconds = Math.Max(
                        1,
                        (long)Math.Ceiling(retryAfter.TotalSeconds)
                    );
                    context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(
                        CultureInfo.InvariantCulture
                    );
                }
                await context
                    .HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
                    .WriteAsync(
                        new ProblemDetailsContext
                        {
                            HttpContext = context.HttpContext,
                            ProblemDetails = ApiProblem.Create(
                                context.HttpContext,
                                429,
                                "Question rate limit reached",
                                "rate_limited"
                            ),
                        }
                    );
            };
        });
        services.AddExceptionHandler<ApiExceptionHandler>();

        return services;
    }

    private static string ToJsonFieldName(string field)
    {
        if (string.IsNullOrEmpty(field) || field.StartsWith('$'))
            return field;
        var parts = field.Split('.');
        for (var index = 0; index < parts.Length; index++)
        {
            var bracket = parts[index].IndexOf('[');
            var property = bracket < 0 ? parts[index] : parts[index][..bracket];
            var suffix = bracket < 0 ? string.Empty : parts[index][bracket..];
            parts[index] =
                (
                    property == "IdempotencyKey"
                        ? "idempotency_key"
                        : JsonNamingPolicy.CamelCase.ConvertName(property)
                ) + suffix;
        }
        return string.Join('.', parts);
    }
}
