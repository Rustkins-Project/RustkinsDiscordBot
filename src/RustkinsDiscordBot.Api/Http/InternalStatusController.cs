using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RustkinsDiscordBot.Api.Http.Responses;
using RustkinsDiscordBot.Api.Security;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Application.Team;

namespace RustkinsDiscordBot.Api.Http;

[ApiController]
[Route("internal/status")]
[Authorize(Policy = SecurityPolicies.InternalApi)]
public sealed class InternalStatusController(
    TeamDirectory teamDirectory,
    IDurableQueueOperations queues,
    ILogger<InternalStatusController> logger,
    TimeProvider timeProvider
) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<InternalStatusResponse>> Get(
        CancellationToken cancellationToken
    ) =>
        Ok(
            new InternalStatusResponse(
                "available",
                teamDirectory.Count,
                await queues.GetStatusesAsync(cancellationToken)
            )
        );

    [HttpPost("queues/{queue}/requeue")]
    public async Task<ActionResult<QueueRequeueResponse>> Requeue(
        string queue,
        CancellationToken cancellationToken
    )
    {
        if (!DurableQueueNames.All.Contains(queue))
            return NotFound(
                ApiProblem.Create(HttpContext, 404, "Unknown durable queue", "queue_not_found")
            );
        var count = await queues.RequeueFailedAsync(
            queue,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        logger.LogWarning("Requeued {Count} failed operations from {Queue}", count, queue);
        return Ok(new QueueRequeueResponse(queue, count));
    }
}
