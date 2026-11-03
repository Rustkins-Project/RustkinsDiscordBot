using RustkinsDiscordBot.Application.PullRequests.Models;

namespace RustkinsDiscordBot.Application.PullRequests.Contracts;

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
    Task<bool> FailAsync(
        Guid deliveryId,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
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
    Task<bool> FailReminderAsync(
        PendingReminder reminder,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    );
}
