using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Api.Http.Responses;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class InternalStatusEndpointTests
{
    private const string ServiceToken = TestHost.ServiceToken;
    private const string AiClientToken = "test-ai-client-token-with-at-least-32-chars";

    [Fact]
    public async Task InternalStatus_InvalidCredentials_ReturnsUnauthorizedProblem()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();

        foreach (var token in new string?[] { null, "wrong-token" })
        {
            client.DefaultRequestHeaders.Authorization = token is null
                ? null
                : new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.GetAsync("/internal/status");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
            var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
            Assert.Equal("unauthenticated", problem?.ErrorCode);
        }
    }

    [Fact]
    public async Task InternalStatus_ValidCredentials_ReturnsConfiguredTeamCount()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ServiceToken
        );

        using var response = await client.GetAsync("/internal/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var status = await response.Content.ReadFromJsonAsync<InternalStatusResponse>();
        Assert.Equal("available", status?.Status);
        Assert.Equal(3, status?.TeamMembersConfigured);
        Assert.Equal(DurableQueueNames.All.Count, status?.Queues.Count);
        Assert.Contains(
            status!.Queues,
            queue => queue.Name == DurableQueueNames.ActivityDigestPublications
        );
        Assert.Contains(
            status.Queues,
            queue => queue.Name == DurableQueueNames.ActivitySummaryPublications
        );
    }

    [Fact]
    public async Task InternalStatus_AiClientCredentials_ReturnForbiddenProblem()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            AiClientToken
        );

        using var response = await client.GetAsync("/internal/status");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal("forbidden", problem?.ErrorCode);
    }

    [Fact]
    public async Task InternalStatus_RequeueWithAiClientCredentials_ReturnsForbiddenProblem()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            AiClientToken
        );

        using var response = await client.PostAsync(
            $"/internal/status/queues/{DurableQueueNames.PullRequestDeliveries}/requeue",
            null
        );

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal("forbidden", problem?.ErrorCode);
    }

    [Fact]
    public async Task InternalStatus_RequeueFailedQueue_IsAuthenticatedAndIdempotent()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        var id = Guid.NewGuid();
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BotDbContext>();
            await db.Database.MigrateAsync();
            db.GitHubDeliveries.Add(
                new GitHubDeliveryRow
                {
                    Id = id,
                    State = "failed",
                    Attempts = 5,
                    LastError = "DiscordException",
                    NextAttemptAt = DateTimeOffset.UtcNow,
                }
            );
            await db.SaveChangesAsync();
        }

        using var unauthorized = await client.PostAsync(
            $"/internal/status/queues/{DurableQueueNames.PullRequestDeliveries}/requeue",
            null
        );
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ServiceToken
        );
        using var first = await client.PostAsync(
            $"/internal/status/queues/{DurableQueueNames.PullRequestDeliveries}/requeue",
            null
        );
        using var second = await client.PostAsync(
            $"/internal/status/queues/{DurableQueueNames.PullRequestDeliveries}/requeue",
            null
        );

        Assert.Equal(1, (await first.Content.ReadFromJsonAsync<QueueRequeueResponse>())?.Requeued);
        Assert.Equal(0, (await second.Content.ReadFromJsonAsync<QueueRequeueResponse>())?.Requeued);
        using var scopeCheck = fixture.Factory.Services.CreateScope();
        var row = await scopeCheck
            .ServiceProvider.GetRequiredService<BotDbContext>()
            .GitHubDeliveries.FindAsync(id);
        Assert.Equal("pending", row?.State);
        Assert.Equal(0, row?.Attempts);
        Assert.Null(row?.LastError);
    }
}
