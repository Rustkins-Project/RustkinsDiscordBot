using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Infrastructure;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class GitHubWebhookTests
{
    [Fact]
    public async Task GitHubWebhook_RequiresSignatureAndDeduplicatesDelivery()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        using (var dependencies = fixture.Factory.Services.CreateScope())
            Assert.NotNull(dependencies.ServiceProvider.GetRequiredService<IPullRequestMessages>());
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
        const string payload = """
            {"repository":{"id":42,"full_name":"Rustkins/bot"},"pull_request":{"number":7}}
            """;
        using (
            var invalid = Request(
                payload,
                "sha256=0000000000000000000000000000000000000000000000000000000000000000"
            )
        )
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(invalid)).StatusCode);
        var signature =
            "sha256="
            + Convert
                .ToHexString(
                    HMACSHA256.HashData(
                        Encoding.UTF8.GetBytes("test-webhook-secret"),
                        Encoding.UTF8.GetBytes(payload)
                    )
                )
                .ToLowerInvariant();
        using (var first = Request(payload, signature))
            Assert.Equal(HttpStatusCode.Accepted, (await client.SendAsync(first)).StatusCode);
        using (var duplicate = Request(payload, signature))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(duplicate)).StatusCode);
        using var scopeAfter = fixture.Factory.Services.CreateScope();
        Assert.Single(
            await scopeAfter
                .ServiceProvider.GetRequiredService<BotDbContext>()
                .GitHubDeliveries.ToListAsync()
        );

        static HttpRequestMessage Request(string body, string signature)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/github")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("X-Hub-Signature-256", signature);
            request.Headers.Add("X-GitHub-Event", "pull_request");
            request.Headers.Add("X-GitHub-Delivery", "19e57558-8b7d-46a0-9369-d91c7b583426");
            return request;
        }
    }

    [Fact]
    public async Task GitHubWebhook_WorkflowRun_QueuesOnlyCompletedAllowedDelivery()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
        const string payload = """
            {"action":"completed","repository":{"id":42,"full_name":"Rustkins/bot"},"workflow_run":{"id":100,"workflow_id":9,"name":"CI","head_branch":"main","head_sha":"abcdef123456","html_url":"https://github.com/Rustkins/bot/actions/runs/100","run_number":1,"run_attempt":2,"conclusion":"failure","pull_requests":[]}}
            """;
        var signature =
            "sha256="
            + Convert
                .ToHexString(
                    HMACSHA256.HashData(
                        Encoding.UTF8.GetBytes("test-webhook-secret"),
                        Encoding.UTF8.GetBytes(payload)
                    )
                )
                .ToLowerInvariant();
        using (var request = Request(payload, signature, Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.Accepted, (await client.SendAsync(request)).StatusCode);
        var id = Guid.NewGuid();
        using (var request = Request(payload, signature, id))
            Assert.Equal(HttpStatusCode.Accepted, (await client.SendAsync(request)).StatusCode);
        using (var request = Request(payload, signature, id))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
        var inProgress = payload.Replace("\"action\":\"completed\"", "\"action\":\"in_progress\"");
        var inProgressSignature =
            "sha256="
            + Convert
                .ToHexString(
                    HMACSHA256.HashData(
                        Encoding.UTF8.GetBytes("test-webhook-secret"),
                        Encoding.UTF8.GetBytes(inProgress)
                    )
                )
                .ToLowerInvariant();
        using (var request = Request(inProgress, inProgressSignature, Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(request)).StatusCode);
        var disallowed = payload.Replace("Rustkins/bot", "Other/bot");
        var disallowedSignature =
            "sha256="
            + Convert
                .ToHexString(
                    HMACSHA256.HashData(
                        Encoding.UTF8.GetBytes("test-webhook-secret"),
                        Encoding.UTF8.GetBytes(disallowed)
                    )
                )
                .ToLowerInvariant();
        using (var request = Request(disallowed, disallowedSignature, Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(request)).StatusCode);
        var pullRequestRun = payload.Replace(
            "\"pull_requests\":[]",
            "\"pull_requests\":[{\"number\":7}]"
        );
        var pullRequestSignature =
            "sha256="
            + Convert
                .ToHexString(
                    HMACSHA256.HashData(
                        Encoding.UTF8.GetBytes("test-webhook-secret"),
                        Encoding.UTF8.GetBytes(pullRequestRun)
                    )
                )
                .ToLowerInvariant();
        using (var request = Request(pullRequestRun, pullRequestSignature, Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.Accepted, (await client.SendAsync(request)).StatusCode);
        using var scopeAfter = fixture.Factory.Services.CreateScope();
        var rows = await scopeAfter
            .ServiceProvider.GetRequiredService<BotDbContext>()
            .CiWorkflowDeliveries.ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.Equal(2, rows.Count(row => row.RefKey == "branch:main" && row.Attempt == 2));
        Assert.Contains(rows, row => row.RefKey == "pr:7" && row.RefLabel.Contains("PR #7"));

        static HttpRequestMessage Request(string body, string signature, Guid id)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/github")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("X-Hub-Signature-256", signature);
            request.Headers.Add("X-GitHub-Event", "workflow_run");
            request.Headers.Add("X-GitHub-Delivery", id.ToString());
            return request;
        }
    }
}
