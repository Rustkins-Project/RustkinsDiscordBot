using System.Net;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.PullRequests;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Application.Reliability;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.UnitTests;

public sealed class PullRequestWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly PullRequestKey Key = new(42, "Rustkins/bot", 7);

    [Fact]
    public async Task ProcessAsync_CompletesDeliveriesAndReminderOutbox()
    {
        var deliveryId = Guid.NewGuid();
        var store = new Store
        {
            Due = [new PendingPullRequest(deliveryId, Key)],
            ReminderCandidates = [Tracked()],
        };
        var messages = new Messages();
        var coordinator = new PullRequestCoordinator(new Source(), messages, store, Team());
        using var context = new WorkerTestContext(store, coordinator);
        var worker = Worker(context, store);

        await worker.ProcessAsync(default);

        Assert.Equal([deliveryId], store.CompletedDeliveries);
        Assert.NotNull(store.Saved);
        Assert.Equal([new PendingReminder(Key, 1)], store.CompletedReminders);
        Assert.Single(messages.Reminders);
    }

    [Fact]
    public async Task ProcessAsync_ClassifiesFailuresAndContinuesTheCycle()
    {
        var deliveryId = Guid.NewGuid();
        var retryAt = Now.AddMinutes(4);
        var store = new Store
        {
            Due = [new PendingPullRequest(deliveryId, Key)],
            ReminderCandidates = [Tracked()],
            PendingReminders = [new PendingReminder(Key, 2)],
        };
        var coordinator = new PullRequestCoordinator(
            new Source
            {
                Failure = new ExternalRequestException(
                    "github",
                    HttpStatusCode.TooManyRequests,
                    retryAt
                ),
            },
            new Messages(),
            store,
            Team()
        );
        using var context = new WorkerTestContext(store, coordinator);

        await Worker(context, store).ProcessAsync(default);

        var deliveryFailure = Assert.Single(store.DeliveryFailures);
        Assert.Equal((deliveryId, "github_http_429", true, retryAt), deliveryFailure);
        var reminderFailure = Assert.Single(store.ReminderFailures);
        Assert.Equal((new PendingReminder(Key, 2), true, retryAt), reminderFailure);
        Assert.Empty(store.CompletedDeliveries);
    }

    private static PullRequestWorker Worker(WorkerTestContext context, Store store) =>
        new(
            context.Scopes,
            Options.Create(
                new PullRequestOptions
                {
                    ReminderDelayHours = 48,
                    ReminderIntervalHours = 24,
                    MaxAutomaticReminders = 2,
                }
            ),
            TestLogger<PullRequestWorker>.Instance,
            new FixedTimeProvider(Now)
        );

    private static TrackedPullRequest Tracked() =>
        new(Key, 10, 20, PullRequestState.Open, Now.AddDays(-3), null, 0);

    private static TeamDirectory Team() =>
        new([new TeamMemberInput(1, "alice"), new(2, "bob"), new(3, "charlie")]);

    private sealed class Source : IPullRequestSource
    {
        public Exception? Failure { get; init; }

        public Task<PullRequestSnapshot> GetAsync(
            PullRequestKey key,
            CancellationToken cancellationToken
        )
        {
            if (Failure is not null)
                throw Failure;
            return Task.FromResult(
                new PullRequestSnapshot(
                    42,
                    "Rustkins/bot",
                    7,
                    "Title",
                    "alice",
                    null,
                    "https://github.com/Rustkins/bot/pull/7",
                    "feature",
                    "main",
                    "abc",
                    PullRequestState.Open,
                    Now.AddDays(-3),
                    ["bob"],
                    [],
                    0,
                    0,
                    [],
                    [],
                    "success"
                )
            );
        }
    }

    private sealed class Messages : IPullRequestMessages
    {
        public List<PendingReminder> Reminders { get; } = [];

        public Task<DiscordMessageReference> UpsertAsync(
            PullRequestSnapshot snapshot,
            DiscordMessageReference? message,
            string content,
            IReadOnlyList<ulong> mentions,
            CancellationToken cancellationToken
        ) => Task.FromResult(new DiscordMessageReference(10, 20));

        public Task RemindAsync(
            PullRequestSnapshot snapshot,
            int ordinal,
            IReadOnlyList<ulong> mentions,
            CancellationToken cancellationToken
        )
        {
            Reminders.Add(new PendingReminder(Key, ordinal));
            return Task.CompletedTask;
        }
    }

    private sealed class Store : IPullRequestStore
    {
        public IReadOnlyList<PendingPullRequest> Due { get; init; } = [];
        public IReadOnlyList<TrackedPullRequest> ReminderCandidates { get; init; } = [];
        public List<PendingReminder> PendingReminders { get; init; } = [];
        public List<Guid> CompletedDeliveries { get; } = [];
        public List<PendingReminder> CompletedReminders { get; } = [];
        public List<(Guid, string, bool, DateTimeOffset?)> DeliveryFailures { get; } = [];
        public List<(PendingReminder, bool, DateTimeOffset?)> ReminderFailures { get; } = [];
        public TrackedPullRequest? Saved { get; private set; }

        public Task<bool> EnqueueAsync(
            Guid deliveryId,
            string eventName,
            PullRequestKey key,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<PendingPullRequest>> GetDueAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.FromResult(Due);

        public Task<TrackedPullRequest?> FindAsync(
            PullRequestKey key,
            CancellationToken cancellationToken
        ) => Task.FromResult(Saved);

        public Task SaveAsync(TrackedPullRequest tracked, CancellationToken cancellationToken)
        {
            Saved = tracked;
            return Task.CompletedTask;
        }

        public Task CompleteAsync(Guid deliveryId, CancellationToken cancellationToken)
        {
            CompletedDeliveries.Add(deliveryId);
            return Task.CompletedTask;
        }

        public Task<bool> FailAsync(
            Guid deliveryId,
            DateTimeOffset now,
            string error,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        )
        {
            DeliveryFailures.Add((deliveryId, error, retryable, retryNotBefore));
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<TrackedPullRequest>> GetReminderCandidatesAsync(
            DateTimeOffset now,
            int maxReminders,
            CancellationToken cancellationToken
        ) => Task.FromResult(ReminderCandidates);

        public Task<bool> ReserveReminderAsync(
            PullRequestKey key,
            int ordinal,
            DateTimeOffset now,
            CancellationToken cancellationToken
        )
        {
            PendingReminders.Add(new PendingReminder(key, ordinal));
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<PendingReminder>> GetPendingRemindersAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.FromResult<IReadOnlyList<PendingReminder>>([.. PendingReminders]);

        public Task CompleteReminderAsync(
            PendingReminder reminder,
            CancellationToken cancellationToken
        )
        {
            CompletedReminders.Add(reminder);
            return Task.CompletedTask;
        }

        public Task<bool> FailReminderAsync(
            PendingReminder reminder,
            DateTimeOffset now,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        )
        {
            ReminderFailures.Add((reminder, retryable, retryNotBefore));
            return Task.FromResult(true);
        }
    }
}
