using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Infrastructure;

namespace RustkinsDiscordBot.Api.Http;

[ApiController]
[Route("health")]
public sealed class HealthController(BotDbContext db) : ControllerBase
{
    [HttpGet("live")]
    public ActionResult<HealthResponse> Live() => Ok(new HealthResponse("live"));

    [HttpGet("ready")]
    public async Task<ActionResult<HealthResponse>> Ready(CancellationToken cancellationToken)
    {
        try
        {
            if (
                await db.Database.CanConnectAsync(cancellationToken)
                && !(await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any()
            )
                return Ok(new HealthResponse("ready"));
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Readiness fails closed when storage is unavailable.
        }

        return StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}

public sealed record HealthResponse(string Status);
