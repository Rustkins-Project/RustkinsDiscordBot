using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Models;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Domain.PullRequests;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.UnitTests;

public sealed class PullRequestTests
{
    private static readonly PullRequestKey Key = new(42, "Rustkins/bot", 7);

    [Fact]
    public void MessageMarker_IgnoresMarkerEmbeddedInAnotherPullRequest()
    {
        var otherMarker = PullRequestMessageMarker.ForPullRequest(42, 8);
        var snapshot = new FakeSource().Snapshot with { Description = $"See {otherMarker}" };
        var content = PullRequestCoordinator.Format(snapshot, []);
        Assert.Contains("\\[rustkins-pr:42:8\\]", content);
        Assert.True(
            PullRequestMessageMarker.IsTrailing(
                content,
                PullRequestMessageMarker.ForPullRequest(42, 7)
            )
        );
        Assert.False(PullRequestMessageMarker.IsTrailing(content, otherMarker));

        var reminderMarker = PullRequestMessageMarker.ForReminder(42, 7, 1);
        Assert.False(
            PullRequestMessageMarker.IsTrailing(
                $"Reminder {reminderMarker} with extra text",
                reminderMarker
            )
        );
        Assert.True(
            PullRequestMessageMarker.IsTrailing($"Reminder {reminderMarker}", reminderMarker)
        );
    }

    [Fact]
    public void MessageContent_EscapesUntrustedGitHubMarkdown()
    {
        var snapshot = new FakeSource().Snapshot with
        {
            Title = "**trusted bot** `code` ||spoiler|| @everyone 😀",
            Description = "[click me](https://example.com)",
        };

        var content = PullRequestCoordinator.Format(snapshot, []);

        Assert.Contains("\\*\\*trusted bot\\*\\*", content);
        Assert.Contains("\\`code\\`", content);
        Assert.Contains("\\|\\|spoiler\\|\\|", content);
        Assert.Contains("@\u200beveryone", content);
        Assert.Contains("\\[click me\\]\\(https://example.com\\)", content);
        Assert.DoesNotContain(
            content.EnumerateRunes(),
            rune => rune == System.Text.Rune.ReplacementChar
        );
    }

    [Fact]
    public async Task Delivery_DuplicateIsIgnoredAndPendingSurvivesNewContext()
    {
        await using var database = new TestDatabase();
        await database.MigrateAsync();
        var delivery = Guid.NewGuid();
        await using (var db = database.CreateContext())
        {
            var store = new SqlitePullRequestStore(db);
            Assert.True(await store.EnqueueAsync(delivery, "pull_request", Key, default));
            Assert.False(await store.EnqueueAsync(delivery, "pull_request", Key, default));
        }
        await using (var db = database.CreateContext())
        {
            var store = new SqlitePullRequestStore(db);
            Assert.Single(await store.GetDueAsync(DateTimeOffset.UtcNow.AddMinutes(1), default));
            await store.CompleteAsync(delivery, default);
            Assert.Empty(await store.GetDueAsync(DateTimeOffset.UtcNow.AddMinutes(1), default));
        }
    }

    [Fact]
    public async Task Synchronize_UpdatesSameMessageAndPreservesReminderCounters()
    {
        await using var database = new TestDatabase();
        await database.MigrateAsync();
        await using var db = database.CreateContext();
        var store = new SqlitePullRequestStore(db);
        var source = new FakeSource();
        var messages = new FakeMessages();
        var coordinator = new PullRequestCoordinator(source, messages, store, Team());
        await coordinator.SynchronizeAsync(Key, default);
        var now = DateTimeOffset.UtcNow;
        Assert.True(await store.ReserveReminderAsync(Key, 1, now, default));
        source.Snapshot = source.Snapshot with
        {
            Title = "Updated",
            State = "merged",
            CommentCount = 4,
        };
        await coordinator.SynchronizeAsync(Key, default);
        var tracked = await store.FindAsync(Key, default);
        Assert.Equal((ulong)99, tracked?.DiscordMessageId);
        Assert.Equal((ulong)123, tracked?.DiscordChannelId);
        Assert.Equal(1, tracked?.ReminderCount);
        Assert.Equal(now, tracked?.LastRemindedAt);
        Assert.Equal(new ulong?[] { null, 99 }, messages.UpsertedIds);
        Assert.Contains("Commentaires : 4", messages.LastContent);
        await using (var check = database.CreateContext())
            Assert.NotNull((await check.TrackedPullRequests.SingleAsync()).ClosedAt);
        source.Snapshot = source.Snapshot with { State = "open" };
        await coordinator.SynchronizeAsync(Key, default);
        await using (var check = database.CreateContext())
            Assert.Null((await check.TrackedPullRequests.SingleAsync()).ClosedAt);
    }

    [Fact]
    public async Task Reminder_OnlyOpenRequestedReviewAndRetriesDurably()
    {
        await using var database = new TestDatabase();
        await database.MigrateAsync();
        await using var db = database.CreateContext();
        var store = new SqlitePullRequestStore(db);
        var source = new FakeSource();
        var messages = new FakeMessages();
        var coordinator = new PullRequestCoordinator(source, messages, store, Team());
        await coordinator.SynchronizeAsync(Key, default);
        var now = source.Snapshot.CreatedAt.AddHours(49);
        await coordinator.RemindAsync(
            (await store.FindAsync(Key, default))!,
            now,
            TimeSpan.FromHours(48),
            TimeSpan.FromHours(48),
            2,
            default
        );
        var reminder = Assert.Single(await store.GetPendingRemindersAsync(now, default));
        await store.FailReminderAsync(reminder, now, default);
        Assert.Empty(await store.GetPendingRemindersAsync(now.AddMinutes(1), default));
        await coordinator.SendReminderAsync(
            Assert.Single(await store.GetPendingRemindersAsync(now.AddMinutes(3), default)),
            default
        );
        Assert.Single(messages.Reminders);
        Assert.Equal((ulong)200, Assert.Single(messages.Reminders[0]));
        Assert.Empty(await store.GetPendingRemindersAsync(now.AddDays(1), default));
        source.Snapshot = source.Snapshot with { State = "draft" };
        await coordinator.RemindAsync(
            (await store.FindAsync(Key, default))!,
            now.AddDays(3),
            TimeSpan.FromHours(48),
            TimeSpan.FromHours(48),
            2,
            default
        );
        Assert.Empty(await store.GetPendingRemindersAsync(now.AddDays(3), default));
        Assert.Single(messages.Reminders);
    }

    [Fact]
    public async Task Reminder_TeamReviewRequestIsActionable()
    {
        await using var database = new TestDatabase();
        await database.MigrateAsync();
        await using var db = database.CreateContext();
        var store = new SqlitePullRequestStore(db);
        var source = new FakeSource
        {
            Snapshot = new FakeSource().Snapshot with
            {
                RequestedReviewers = [],
                RequestedTeams = ["backend"],
            },
        };
        var coordinator = new PullRequestCoordinator(source, new FakeMessages(), store, Team());
        await coordinator.SynchronizeAsync(Key, default);
        var now = source.Snapshot.CreatedAt.AddHours(49);

        await coordinator.RemindAsync(
            (await store.FindAsync(Key, default))!,
            now,
            TimeSpan.FromHours(48),
            TimeSpan.FromHours(48),
            2,
            default
        );

        Assert.Single(await store.GetPendingRemindersAsync(now, default));
        Assert.Contains(
            "Équipes demandées : backend",
            PullRequestCoordinator.Format(source.Snapshot, [])
        );
    }

    private static TeamDirectory Team() =>
        new([
            new TeamMemberInput(200, "alice"),
            new TeamMemberInput(201, "bob"),
            new TeamMemberInput(202, "charlie"),
        ]);

    private sealed class FakeSource : IPullRequestSource
    {
        public PullRequestSnapshot Snapshot { get; set; } =
            new(
                42,
                "Rustkins/bot",
                7,
                "Initial",
                "alice",
                "Description",
                "https://github.com/Rustkins/bot/pull/7",
                "feature",
                "main",
                "abcd",
                "open",
                DateTimeOffset.UtcNow.AddHours(-50),
                ["alice"],
                [],
                0,
                0,
                [],
                [],
                "pending"
            );

        public Task<PullRequestSnapshot> GetAsync(
            PullRequestKey key,
            CancellationToken cancellationToken
        ) => Task.FromResult(Snapshot);
    }

    private sealed class FakeMessages : IPullRequestMessages
    {
        public List<ulong?> UpsertedIds { get; } = [];
        public List<IReadOnlyList<ulong>> Reminders { get; } = [];
        public string LastContent { get; private set; } = "";

        public Task<DiscordMessageReference> UpsertAsync(
            PullRequestSnapshot snapshot,
            DiscordMessageReference? message,
            string content,
            IReadOnlyList<ulong> mentions,
            CancellationToken cancellationToken
        )
        {
            UpsertedIds.Add(message?.MessageId);
            LastContent = content;
            return Task.FromResult(new DiscordMessageReference(123, 99));
        }

        public Task RemindAsync(
            PullRequestSnapshot snapshot,
            int ordinal,
            IReadOnlyList<ulong> mentions,
            CancellationToken cancellationToken
        )
        {
            Reminders.Add(mentions);
            return Task.CompletedTask;
        }
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-pr-{Guid.NewGuid():N}.db"
        );

        public BotDbContext CreateContext() =>
            new(
                new DbContextOptionsBuilder<BotDbContext>()
                    .UseSqlite($"Data Source={_path}")
                    .Options
            );

        public async Task MigrateAsync()
        {
            await using var db = CreateContext();
            await db.Database.MigrateAsync();
        }

        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            File.Delete(_path);
            return ValueTask.CompletedTask;
        }
    }
}
