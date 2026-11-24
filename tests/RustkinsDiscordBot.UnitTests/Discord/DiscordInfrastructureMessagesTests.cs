using System.Net;
using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Api.Monitoring;
using RustkinsDiscordBot.Application.Monitoring.Models;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordInfrastructureMessagesTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExistingMarker_PreventsDuplicateSend()
    {
        var notification = Notification();
        var client = new FakeDiscordRestClient();
        client.ForumPosts.Add(
            new DiscordForumPost(90, 90, 30, $"Infrastructure [rustkins-infra:{notification.Id:N}]")
        );
        client.Messages.Add(
            new DiscordRestMessage(
                90,
                client.CurrentUserId,
                $"already sent [rustkins-infra:{notification.Id:N}]",
                CreatedAt
            )
        );
        var messages = CreateMessages(client);

        await messages.SendAsync(notification, default);

        Assert.Empty(client.PostCreations);
    }

    [Fact]
    public async Task MissingMarker_SendsSanitizedNotificationWithoutMentions()
    {
        var client = new FakeDiscordRestClient();
        var messages = CreateMessages(client);

        await messages.SendAsync(Notification(), default);

        var post = Assert.Single(client.PostCreations);
        Assert.Equal((ulong)30, post.ForumId);
        Assert.Empty(post.AllowedUserIds);
        Assert.Contains("build", post.Content);
        Assert.Contains("@\u200beveryone", post.Content);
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
            messages.SendAsync(Notification(), default)
        );
        Assert.Same(rateLimit, thrown);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            messages.SendAsync(Notification(), cancellation.Token)
        );
    }

    [Fact]
    public async Task Forbidden_IsPropagatedWithoutRetryingSend()
    {
        var forbidden = new RestException(
            HttpStatusCode.Forbidden,
            "Forbidden",
            new RestError(50013, "Missing Permissions", null)
        );
        var client = new FakeDiscordRestClient();
        client.SendFailures.Enqueue(forbidden);
        var messages = CreateMessages(client);

        var thrown = await Assert.ThrowsAsync<RestException>(() =>
            messages.SendAsync(Notification(), default)
        );

        Assert.Same(forbidden, thrown);
        Assert.Single(client.PostCreations);
    }

    private static DiscordInfrastructureMessages CreateMessages(FakeDiscordRestClient client) =>
        new(
            client,
            new DiscordMessageReconciler(client),
            Options.Create(
                new DiscordOptions
                {
                    GuildId = 1,
                    Channels = new DiscordChannelOptions { Infrastructure = 30 },
                }
            )
        );

    private static InfrastructureNotification Notification() =>
        new(
            Guid.NewGuid(),
            InfrastructureNotificationKind.RunnerOffline,
            "runner @everyone",
            "build",
            "https://github.com/Rustkins/bot/actions",
            CreatedAt
        );
}
