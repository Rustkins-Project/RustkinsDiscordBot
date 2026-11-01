using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace RustkinsDiscordBot.Api.Http;

internal static class ApiProblem
{
    public static ProblemDetails Create(
        HttpContext context,
        int status,
        string title,
        string errorCode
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
        return problem;
    }
}
