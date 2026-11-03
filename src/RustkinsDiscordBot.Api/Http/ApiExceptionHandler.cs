using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using RustkinsDiscordBot.Application.Questions;

namespace RustkinsDiscordBot.Api.Http;

internal sealed class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ApiExceptionHandler> logger
) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        var (status, title, errorCode, errors) = exception switch
        {
            QuestionValidationException validation => (
                StatusCodes.Status422UnprocessableEntity,
                "Invalid question",
                "invalid_question",
                validation.Errors
            ),
            QuestionConflictException => (
                StatusCodes.Status409Conflict,
                "Idempotency key conflict",
                "idempotency_conflict",
                null
            ),
            QuestionNotFoundException => (
                StatusCodes.Status404NotFound,
                "Question not found",
                "question_not_found",
                null
            ),
            _ => (
                StatusCodes.Status500InternalServerError,
                "Unexpected server error",
                "unexpected_error",
                null
            ),
        };
        if (status == StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Unhandled HTTP request failure");
        httpContext.Response.StatusCode = status;
        await problemDetailsService.WriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = ApiProblem.Create(httpContext, status, title, errorCode, errors),
            }
        );
        return true;
    }
}
