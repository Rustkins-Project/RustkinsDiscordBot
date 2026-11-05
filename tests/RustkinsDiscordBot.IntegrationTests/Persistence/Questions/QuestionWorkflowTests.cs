using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Domain.Questions;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Questions;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class QuestionWorkflowTests
{
    [Fact]
    public async Task Workflow_UsesInjectedTimeForCreatedAndValidatedInstants()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rustkins-time-{Guid.NewGuid():N}.db");
        var connection = $"Data Source={path}";
        var expected = new DateTimeOffset(2026, 11, 3, 14, 30, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(expected);
        try
        {
            await using var db = CreateContext(connection);
            await db.Database.MigrateAsync();
            var store = new SqliteQuestionStore(db, timeProvider);
            var workflow = new QuestionWorkflow(store, new FakeMessages(), Team(), timeProvider);

            var question = await workflow.AskAsync(
                "alice",
                new AskQuestion(Guid.NewGuid(), "Choix", "Quelle option ?", "Contexte", []),
                default
            );
            await store.MarkPublishedAsync(
                question.Id,
                new QuestionMessageLocation(456, 124, 900, 901),
                default
            );
            Assert.True(
                await workflow.AnswerAsync(
                    new AnswerSelection(456, 901, 902, "Réponse", 200, 201),
                    default
                )
            );

            var answered = await workflow.GetAsync(question.Id, "alice", default);
            Assert.Equal(expected, question.CreatedAt);
            Assert.Equal(expected, answered?.Answer?.ValidatedAt);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }

    [Fact]
    public async Task PendingPublicationAndAnswerNotice_ResumeAcrossContexts()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rustkins-question-{Guid.NewGuid():N}.db");
        var connection = $"Data Source={path}";
        var messages = new FakeMessages();
        try
        {
            await using (var db = CreateContext(connection))
                await db.Database.MigrateAsync();
            Guid id;
            await using (var db = CreateContext(connection))
            {
                var workflow = new QuestionWorkflow(
                    new SqliteQuestionStore(db),
                    messages,
                    Team(),
                    TimeProvider.System
                );
                var question = await workflow.AskAsync(
                    "alice",
                    new AskQuestion(Guid.NewGuid(), "Choix", "Quelle option ?", "Contexte", []),
                    default
                );
                id = question.Id;
            }
            await using (var db = CreateContext(connection))
            {
                var store = new SqliteQuestionStore(db);
                var pending = Assert.Single(
                    await store.GetDuePublicationsAsync(
                        DateTimeOffset.UtcNow.AddMinutes(1),
                        default
                    )
                );
                Assert.Equal(id, pending.Id);
                var workflow = new QuestionWorkflow(store, messages, Team(), TimeProvider.System);
                await workflow.PublishAsync(pending, default);
                Assert.Empty(
                    await store.GetDuePublicationsAsync(
                        DateTimeOffset.UtcNow.AddMinutes(1),
                        default
                    )
                );
            }
            await using (var db = CreateContext(connection))
            {
                var store = new SqliteQuestionStore(db);
                var workflow = new QuestionWorkflow(store, messages, Team(), TimeProvider.System);
                var published = await workflow.GetAsync(id, "alice", default);
                Assert.Equal("https://discord.com/channels/456/901", published?.ThreadUrl);
                Assert.True(
                    await workflow.AnswerAsync(
                        new AnswerSelection(456, 901, 902, " Réponse\n", 200, 201),
                        default
                    )
                );
            }
            await using (var db = CreateContext(connection))
            {
                var store = new SqliteQuestionStore(db);
                var notice = Assert.Single(
                    await store.GetDueAnswerNoticesAsync(
                        DateTimeOffset.UtcNow.AddMinutes(1),
                        default
                    )
                );
                Assert.Equal(" Réponse\n", notice.Answer?.Content);
                var workflow = new QuestionWorkflow(store, messages, Team(), TimeProvider.System);
                await workflow.NotifyAnsweredAsync(notice, default);
                Assert.Empty(
                    await store.GetDueAnswerNoticesAsync(
                        DateTimeOffset.UtcNow.AddMinutes(1),
                        default
                    )
                );
                Assert.Equal(1, messages.Publications);
                Assert.Equal(1, messages.Notices);
                var repaired = await store.FindAsync(id, default);
                Assert.Equal((ulong)910, repaired?.MessageId);
                Assert.Equal((ulong)911, repaired?.ThreadId);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }

    private static BotDbContext CreateContext(string connection) =>
        new(new DbContextOptionsBuilder<BotDbContext>().UseSqlite(connection).Options);

    private static TeamDirectory Team() =>
        new([
            new TeamMemberInput(200, "alice"),
            new TeamMemberInput(201, "bob"),
            new TeamMemberInput(202, "charlie"),
        ]);

    private sealed class FakeMessages : IQuestionMessages
    {
        public int Publications { get; private set; }
        public int Notices { get; private set; }

        public Task<QuestionMessageLocation> PublishAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        )
        {
            Publications++;
            return Task.FromResult(new QuestionMessageLocation(456, 124, 900, 901));
        }

        public Task<QuestionMessageLocation> NotifyAnsweredAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        )
        {
            Notices++;
            return Task.FromResult(new QuestionMessageLocation(456, 124, 910, 911));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
