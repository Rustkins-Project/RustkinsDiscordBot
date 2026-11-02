using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Http;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostHttpServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotHttp(this IServiceCollection services)
    {
        services.AddControllers();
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
}
