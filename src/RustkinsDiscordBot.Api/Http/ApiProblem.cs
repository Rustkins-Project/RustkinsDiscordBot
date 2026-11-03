using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace RustkinsDiscordBot.Api.Http;

internal static class ApiProblem
{
    public static ProblemDetails Create(
        HttpContext context,
        int status,
        string title,
        string errorCode,
        IReadOnlyDictionary<string, string[]>? errors = null
    )
    {
        var problem = new ProblemDetails
        {
            Type = "about:blank",
            Title = title,
            Status = status,
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        if (errors is not null)
            problem.Extensions["errors"] = errors;
        return problem;
    }
}
