using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.UnitTests;

public sealed class AnswerInteractionHandlerTests
{
    private const ulong GuildId = 10;
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task KnownCommand_ValidatesTheSelectedAnswer()
    {
        var store = new Store { Question = Question() };
        using var context = Context(store);
        var command = new Interaction();

        await Handler(context).HandleAsync(command);

        Assert.True(command.Deferred);
        Assert.Equal("Réponse validée. Le bot met à jour la question.", command.Response);
        var selection = Assert.IsType<AnswerSelection>(store.AcceptedSelection);
        Assert.Equal(command.TargetMessageId, selection.MessageId);
        Assert.Equal(command.UserId, selection.ValidatedByDiscordId);
    }

    [Fact]
    public async Task WrongGuildOrChannel_IsRejectedBeforeResolvingTheWorkflow()
    {
        var store = new Store { Question = Question() };
        using var context = Context(store);
        var command = new Interaction { GuildId = GuildId + 1 };

        await Handler(context).HandleAsync(command);

        Assert.True(command.Deferred);
        Assert.Equal("Ce message n'appartient pas à une question de ce serveur.", command.Response);
        Assert.Null(store.AcceptedSelection);
    }

    [Fact]
    public async Task UnauthorizedValidator_GetsARefusalAndIsAudited()
    {
        var store = new Store { Question = Question() };
        using var context = Context(store);
        var command = new Interaction { UserId = 999 };

        await Handler(context).HandleAsync(command);

        Assert.StartsWith("Validation refusée", command.Response);
        Assert.NotNull(store.RejectedSelection);
    }

    [Fact]
    public async Task WorkflowFailure_IsConvertedToAnEphemeralError()
    {
        var store = new Store { Failure = new InvalidOperationException("database unavailable") };
        using var context = Context(store);
        var command = new Interaction();

        await Handler(context).HandleAsync(command);

        Assert.Equal("La validation a échoué. Réessayez plus tard.", command.Response);
    }

    [Fact]
    public async Task UnrelatedCommand_IsIgnoredWithoutAcknowledgement()
    {
        var store = new Store();
        using var context = Context(store);
        var command = new Interaction { Name = "Other command" };

        await Handler(context).HandleAsync(command);

        Assert.False(command.Deferred);
        Assert.Null(command.Response);
    }

    private static WorkerTestContext Context(Store store)
    {
        var workflow = new QuestionWorkflow(
            store,
            new Messages(),
            new TeamDirectory([new TeamMemberInput(1, "alice"), new(2, "bob"), new(3, "charlie")]),
            new FixedTimeProvider(Now)
        );
        return new WorkerTestContext(store, workflow);
    }

    private static AnswerInteractionHandler Handler(WorkerTestContext context) =>
        new(
            context.Scopes,
            Options.Create(new DiscordOptions { GuildId = GuildId }),
            TestLogger<AnswerInteractionHandler>.Instance
        );

    private static TeamQuestion Question() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "alice",
            "hash",
            "title",
            "question",
            "context",
            [],
            QuestionStatus.Pending,
            Now,
            GuildId,
            20,
            30,
            40,
            null
        );

    private sealed class Interaction : IAnswerInteraction
    {
        public string Name { get; init; } = QuestionCommandRegistrar.CommandName;
        public ulong? GuildId { get; init; } = AnswerInteractionHandlerTests.GuildId;
        public ulong ChannelId { get; init; } = 40;
        public ulong TargetChannelId { get; init; } = 40;
        public ulong TargetMessageId { get; init; } = 50;
        public string TargetContent { get; init; } = "The answer";
        public ulong TargetAuthorId { get; init; } = 2;
        public ulong UserId { get; init; } = 1;
        public bool Deferred { get; private set; }
        public string? Response { get; private set; }

        public ValueTask DeferAsync()
        {
            Deferred = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask RespondAsync(string content)
        {
            Response = content;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Messages : IQuestionMessages
    {
        public Task<QuestionMessageLocation> PublishAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<QuestionMessageLocation> NotifyAnsweredAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }

    private sealed class Store : IQuestionStore
    {
        public TeamQuestion? Question { get; init; }
        public Exception? Failure { get; init; }
        public AnswerSelection? AcceptedSelection { get; private set; }
        public AnswerSelection? RejectedSelection { get; private set; }

        public Task<TeamQuestion> CreateOrFindAsync(
            TeamQuestion question,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<TeamQuestion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TeamQuestion?> FindByThreadAsync(
            ulong threadId,
            CancellationToken cancellationToken
        )
        {
            if (Failure is not null)
                throw Failure;
            return Task.FromResult(Question);
        }

        public Task<IReadOnlyList<TeamQuestion>> GetDuePublicationsAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task MarkPublishedAsync(
            Guid id,
            QuestionMessageLocation location,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<bool> FailPublicationAsync(
            Guid id,
            DateTimeOffset now,
            string error,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        ) => throw new NotSupportedException();

        public Task<bool> TryAnswerAsync(
            Guid id,
            ValidatedAnswer answer,
            CancellationToken cancellationToken
        )
        {
            AcceptedSelection = new AnswerSelection(
                GuildId,
                40,
                answer.MessageId,
                answer.Content,
                answer.AnsweredByDiscordId,
                answer.ValidatedByDiscordId
            );
            return Task.FromResult(true);
        }

        public Task RecordRejectedValidationAsync(
            AnswerSelection selection,
            CancellationToken cancellationToken
        )
        {
            RejectedSelection = selection;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<TeamQuestion>> GetDueAnswerNoticesAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task MarkAnswerNotifiedAsync(
            Guid id,
            QuestionMessageLocation location,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<bool> FailAnswerNoticeAsync(
            Guid id,
            DateTimeOffset now,
            string error,
            CancellationToken cancellationToken,
            bool retryable = true,
            DateTimeOffset? retryNotBefore = null
        ) => throw new NotSupportedException();
    }
}
