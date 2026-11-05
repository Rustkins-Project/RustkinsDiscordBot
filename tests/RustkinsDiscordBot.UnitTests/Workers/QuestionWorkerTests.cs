using System.Net;
using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.UnitTests;

public sealed class QuestionWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProcessAsync_PublishesQuestionsAndAnswerNotices()
    {
        var pending = Question(QuestionStatus.Pending);
        var answered = Question(
            QuestionStatus.Answered,
            new ValidatedAnswer(99, "answer", 2, 1, Now)
        );
        var store = new Store { Publications = [pending], AnswerNotices = [answered] };
        var workflow = new QuestionWorkflow(
            store,
            new Messages(),
            Team(),
            new FixedTimeProvider(Now)
        );
        using var context = new WorkerTestContext(store, workflow);

        await Worker(context).ProcessAsync(default);

        Assert.Equal([pending.Id], store.Published);
        Assert.Equal([answered.Id], store.AnswerNotified);
        Assert.Empty(store.PublicationFailures);
        Assert.Empty(store.AnswerFailures);
    }

    [Fact]
    public async Task ProcessAsync_RecordsEachProviderFailureAndContinues()
    {
        var pending = Question(QuestionStatus.Pending);
        var answered = Question(QuestionStatus.Answered);
        var store = new Store { Publications = [pending], AnswerNotices = [answered] };
        var workflow = new QuestionWorkflow(
            store,
            new Messages
            {
                Failure = new HttpRequestException("offline", null, HttpStatusCode.BadGateway),
            },
            Team(),
            new FixedTimeProvider(Now)
        );
        using var context = new WorkerTestContext(store, workflow);

        await Worker(context).ProcessAsync(default);

        Assert.Equal((pending.Id, "http_http_502", true), Assert.Single(store.PublicationFailures));
        Assert.Equal((answered.Id, "http_http_502", true), Assert.Single(store.AnswerFailures));
    }

    private static QuestionWorker Worker(WorkerTestContext context) =>
        new(context.Scopes, TestLogger<QuestionWorker>.Instance, new FixedTimeProvider(Now));

    private static TeamDirectory Team() =>
        new([new TeamMemberInput(1, "alice"), new(2, "bob"), new(3, "charlie")]);

    private static TeamQuestion Question(QuestionStatus status, ValidatedAnswer? answer = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "alice",
            "hash",
            "title",
            "question",
            "context",
            [],
            status,
            Now,
            10,
            20,
            30,
            40,
            answer
        );

    private sealed class Messages : IQuestionMessages
    {
        public Exception? Failure { get; init; }

        public Task<QuestionMessageLocation> PublishAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        ) => Respond();

        public Task<QuestionMessageLocation> NotifyAnsweredAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        ) => Respond();

        private Task<QuestionMessageLocation> Respond()
        {
            if (Failure is not null)
                throw Failure;
            return Task.FromResult(new QuestionMessageLocation(10, 20, 30, 40));
        }
    }

    private sealed class Store : IQuestionStore
    {
        public IReadOnlyList<TeamQuestion> Publications { get; init; } = [];
        public IReadOnlyList<TeamQuestion> AnswerNotices { get; init; } = [];
        public List<Guid> Published { get; } = [];
        public List<Guid> AnswerNotified { get; } = [];
        public List<(Guid, string, bool)> PublicationFailures { get; } = [];
        public List<(Guid, string, bool)> AnswerFailures { get; } = [];

        public Task<TeamQuestion> CreateOrFindAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<TeamQuestion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TeamQuestion?> FindByThreadAsync(
            ulong threadId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<TeamQuestion>> GetDuePublicationsAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.FromResult(Publications);

        public Task MarkPublishedAsync(
            Guid id,
            QuestionMessageLocation location,
            CancellationToken cancellationToken
        )
        {
            Published.Add(id);
            return Task.CompletedTask;
        }

        public Task<bool> FailPublicationAsync(
            Guid id,
            DateTimeOffset now,
            string error,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        )
        {
            PublicationFailures.Add((id, error, retryable));
            return Task.FromResult(true);
        }

        public Task<bool> TryAnswerAsync(
            Guid id,
            ValidatedAnswer answer,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task RecordRejectedValidationAsync(
            AnswerSelection selection,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<TeamQuestion>> GetDueAnswerNoticesAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => Task.FromResult(AnswerNotices);

        public Task MarkAnswerNotifiedAsync(
            Guid id,
            QuestionMessageLocation location,
            CancellationToken cancellationToken
        )
        {
            AnswerNotified.Add(id);
            return Task.CompletedTask;
        }

        public Task<bool> FailAnswerNoticeAsync(
            Guid id,
            DateTimeOffset now,
            string error,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        )
        {
            AnswerFailures.Add((id, error, retryable));
            return Task.FromResult(true);
        }
    }
}
