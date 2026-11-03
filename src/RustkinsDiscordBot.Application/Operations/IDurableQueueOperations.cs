namespace RustkinsDiscordBot.Application.Operations;

public interface IDurableQueueOperations
{
    Task<IReadOnlyList<DurableQueueStatus>> GetStatusesAsync(CancellationToken cancellationToken);

    Task<int> RequeueFailedAsync(
        string queue,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
}
