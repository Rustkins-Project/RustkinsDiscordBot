using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.Infrastructure.Operations;

internal static class DurableQueueCheckpoint
{
    public static async Task RecordAsync(
        BotDbContext db,
        string name,
        DateTimeOffset succeededAt,
        CancellationToken cancellationToken
    )
    {
        var row = await db.DurableQueueCheckpoints.FindAsync([name], cancellationToken);
        if (row is null)
        {
            row = new DurableQueueCheckpointRow { Name = name };
            db.DurableQueueCheckpoints.Add(row);
        }
        row.LastSucceededAt = succeededAt;
    }
}
