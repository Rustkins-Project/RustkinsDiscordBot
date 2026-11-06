using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordQuestionMessagesTests
{
    [Fact]
    public void LongQuestion_IsPublishedLosslesslyInBoundedThreadParts()
    {
        var question = CreateQuestion(
            new string('Q', 3990) + " 🦀 fin",
            new string('C', 1990) + " fin"
        );

        var parts = DiscordQuestionMessages.FormatThreadParts(question);
        Assert.True(parts.Count > 1);
        var content = new StringBuilder();
        var strictUtf16 = new UnicodeEncoding(false, false, true);
        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index];
            Assert.True(part.Length <= 2000);
            _ = strictUtf16.GetBytes(part);
            var marker = $"\n[rustkins-question-part:{question.Id:N}:{index}]";
            Assert.EndsWith(marker, part);
            content.Append(part[(part.IndexOf('\n') + 1)..^marker.Length]);
        }
        Assert.Equal(DiscordQuestionMessages.FormatFullQuestion(question), content.ToString());
        Assert.Contains("https://github.com/Rustkins/bot/pull/7", content.ToString());
    }

    [Fact]
    public void ShortQuestion_DoesNotAddThreadParts()
    {
        Assert.Empty(
            DiscordQuestionMessages.FormatThreadParts(CreateQuestion("Question ?", "Contexte"))
        );
    }

    [Fact]
    public async Task Publish_CreatesMessageAndThread()
    {
        var client = new FakeDiscordRestClient { CreatedThread = new(300, 20) };
        client.SentMessageIds.Enqueue(100);
        var messages = CreateMessages(client);

        var location = await messages.PublishAsync(
            CreateQuestion("Question ?", "Contexte"),
            default
        );

        Assert.Equal(new QuestionMessageLocation(1, 20, 100, 300), location);
        var sent = Assert.Single(client.Sends);
        Assert.Equal((ulong)20, sent.ChannelId);
        Assert.Empty(sent.AllowedUserIds);
        var thread = Assert.Single(client.ThreadCreations);
        Assert.Equal((20UL, 100UL, "Titre"), (thread.ChannelId, thread.MessageId, thread.Name));
    }

    [Fact]
    public async Task ExistingThread_IsRecoveredAfterCreateResponseWasLost()
    {
        var client = new FakeDiscordRestClient
        {
            ThreadCreationFailure = new InvalidOperationException("Response lost"),
            RecoveredThread = new DiscordGuildThread(100, 20),
        };
        client.SentMessageIds.Enqueue(100);
        var messages = CreateMessages(client);

        var location = await messages.PublishAsync(
            CreateQuestion("Question ?", "Contexte"),
            default
        );

        Assert.Equal((100UL, 100UL), (location.MessageId, location.ThreadId));
    }

    [Fact]
    public async Task RetryAfterExternalSuccess_DoesNotDuplicateQuestionOrThreadParts()
    {
        var question = CreateQuestion(new string('Q', 4000), new string('C', 2000));
        var parts = DiscordQuestionMessages.FormatThreadParts(question);
        var client = new FakeDiscordRestClient
        {
            ThreadCreationFailure = new InvalidOperationException("Thread already exists"),
            RecoveredThread = new DiscordGuildThread(100, 20),
        };
        client.Messages.Add(
            new DiscordRestMessage(
                100,
                client.CurrentUserId,
                $"question [rustkins-question:{question.Id:N}]",
                question.CreatedAt
            )
        );
        for (var index = 0; index < parts.Count; index++)
        {
            client.Messages.Add(
                new DiscordRestMessage(
                    (ulong)(101 + index),
                    client.CurrentUserId,
                    parts[index],
                    question.CreatedAt
                )
            );
        }
        var messages = CreateMessages(client);

        var location = await messages.PublishAsync(question, default);

        Assert.Equal(new QuestionMessageLocation(1, 20, 100, 100), location);
        Assert.Empty(client.Sends);
        Assert.Single(client.ThreadCreations);
    }

    [Fact]
    public async Task DeletedAnsweredMessage_IsRepublishedWithAnswerNotice()
    {
        var client = new FakeDiscordRestClient { CreatedThread = new DiscordGuildThread(300, 20) };
        client.ModifyFailures.Enqueue(MissingMessage());
        client.SentMessageIds.Enqueue(200);
        client.SentMessageIds.Enqueue(201);
        var messages = CreateMessages(client);
        var answered = CreateQuestion("Question ?", "Contexte") with
        {
            GuildId = 1,
            ChannelId = 20,
            MessageId = 100,
            ThreadId = 101,
            Answer = new ValidatedAnswer(500, "Réponse", 7, 8, DateTimeOffset.UtcNow),
        };

        var location = await messages.NotifyAnsweredAsync(answered, default);

        Assert.Equal(new QuestionMessageLocation(1, 20, 200, 300), location);
        Assert.Equal(2, client.Sends.Count);
        Assert.Contains("Réponse validée", client.Sends[1].Content);
        Assert.Equal((ulong)300, client.Sends[1].ChannelId);
    }

    [Fact]
    public async Task ForbiddenAnsweredMessage_IsNotRepublished()
    {
        var forbidden = new RestException(
            HttpStatusCode.Forbidden,
            "Forbidden",
            new RestError(50013, "Missing Permissions", null)
        );
        var client = new FakeDiscordRestClient();
        client.ModifyFailures.Enqueue(forbidden);
        var messages = CreateMessages(client);
        var answered = CreateQuestion("Question ?", "Contexte") with
        {
            GuildId = 1,
            ChannelId = 20,
            MessageId = 100,
            ThreadId = 101,
            Answer = new ValidatedAnswer(500, "Réponse", 7, 8, DateTimeOffset.UtcNow),
        };

        var thrown = await Assert.ThrowsAsync<RestException>(() =>
            messages.NotifyAnsweredAsync(answered, default)
        );

        Assert.Same(forbidden, thrown);
        Assert.Empty(client.Sends);
    }

    [Fact]
    public async Task RateLimitAndCancellation_ArePropagated()
    {
        var rateLimit = new RestException(
            HttpStatusCode.TooManyRequests,
            "Too Many Requests",
            new RestError(0, "Rate limited", null)
        );
        var client = new FakeDiscordRestClient();
        client.SendFailures.Enqueue(rateLimit);
        var messages = CreateMessages(client);

        var thrown = await Assert.ThrowsAsync<RestException>(() =>
            messages.PublishAsync(CreateQuestion("Question ?", "Contexte"), default)
        );
        Assert.Same(rateLimit, thrown);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            messages.PublishAsync(CreateQuestion("Question ?", "Contexte"), cancellation.Token)
        );
    }

    private static DiscordQuestionMessages CreateMessages(FakeDiscordRestClient client) =>
        new(
            client,
            new DiscordMessageReconciler(client),
            Options.Create(
                new DiscordOptions
                {
                    GuildId = 1,
                    Channels = new DiscordChannelOptions { AgentQuestions = 20 },
                }
            )
        );

    private static RestException MissingMessage() =>
        new(HttpStatusCode.NotFound, "Not Found", new RestError(10008, "Unknown Message", null));

    private static TeamQuestion CreateQuestion(string text, string context) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "alice",
            "hash",
            "Titre",
            text,
            context,
            [new QuestionReference("PR", "https://github.com/Rustkins/bot/pull/7")],
            QuestionStatus.Pending,
            DateTimeOffset.UtcNow,
            null,
            null,
            null,
            null,
            null
        );
}
