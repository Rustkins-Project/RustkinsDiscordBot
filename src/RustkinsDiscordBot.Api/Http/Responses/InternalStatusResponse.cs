using RustkinsDiscordBot.Application.Operations;

namespace RustkinsDiscordBot.Api.Http.Responses;

public sealed record InternalStatusResponse(
    string Status,
    int TeamMembersConfigured,
    IReadOnlyList<DurableQueueStatus> Queues
);

public sealed record QueueRequeueResponse(string Queue, int Requeued);
