using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.Application.PullRequests;

public sealed record PullRequestKey(long RepositoryId, string Repository, int Number);

public sealed record TrackedPullRequest(
    PullRequestKey Key,
    ulong? DiscordChannelId,
    ulong? DiscordMessageId,
    string State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastRemindedAt,
    int ReminderCount
);

public sealed record DiscordMessageReference(ulong ChannelId, ulong MessageId);

public interface IPullRequestSource
{
    Task<PullRequestSnapshot> GetAsync(PullRequestKey key, CancellationToken cancellationToken);
}

public interface IPullRequestMessages
{
    Task<DiscordMessageReference> UpsertAsync(
        PullRequestSnapshot snapshot,
        DiscordMessageReference? message,
        string content,
        IReadOnlyList<ulong> mentions,
        CancellationToken cancellationToken
    );

    Task RemindAsync(
        PullRequestSnapshot snapshot,
        int ordinal,
        IReadOnlyList<ulong> mentions,
        CancellationToken cancellationToken
    );
}

public interface IPullRequestStore
{
    Task<bool> EnqueueAsync(
        Guid deliveryId,
        string eventName,
        PullRequestKey key,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<PendingPullRequest>> GetDueAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<TrackedPullRequest?> FindAsync(PullRequestKey key, CancellationToken cancellationToken);
    Task SaveAsync(TrackedPullRequest tracked, CancellationToken cancellationToken);
    Task CompleteAsync(Guid deliveryId, CancellationToken cancellationToken);
    Task FailAsync(
        Guid deliveryId,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<TrackedPullRequest>> GetReminderCandidatesAsync(
        DateTimeOffset now,
        int maxReminders,
        CancellationToken cancellationToken
    );

    Task<bool> ReserveReminderAsync(
        PullRequestKey key,
        int ordinal,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<PendingReminder>> GetPendingRemindersAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
    Task CompleteReminderAsync(PendingReminder reminder, CancellationToken cancellationToken);
    Task FailReminderAsync(
        PendingReminder reminder,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
}

public sealed record PendingPullRequest(Guid DeliveryId, PullRequestKey Key);

public sealed record PendingReminder(PullRequestKey Key, int Ordinal);
