using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Api.Http.Responses;
using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Api.Questions.Contracts;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Application.Team;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.UnitTests;

public sealed class FoundationTests
{
    private const string ServiceToken = "test-service-token-with-at-least-32-chars";

    [Fact]
    public void TeamDirectory_DuplicateLogin_RejectsConfiguration()
    {
        Assert.Throws<ArgumentException>(() =>
            new TeamDirectory([
                new TeamMemberInput(200, "alice"),
                new TeamMemberInput(201, "bob"),
                new TeamMemberInput(202, "ALICE"),
            ])
        );
    }

    [Fact]
    public void TeamDirectory_ConfiguredMember_MapsLoginAndAllowsValidation()
    {
        var directory = new TeamDirectory([
            new TeamMemberInput(200, "alice"),
            new TeamMemberInput(201, "bob"),
            new TeamMemberInput(202, "charlie"),
        ]);

        Assert.Equal(3, directory.Count);
        Assert.Equal((ulong)200, directory.FindDiscordId("ALICE"));
        Assert.True(directory.CanValidateAnswer(201));
        Assert.False(directory.CanValidateAnswer(999));
    }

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

    [Fact]
    public async Task OpenApi_DevelopmentDocument_DescribesInternalStatus()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(
            document.RootElement.GetProperty("paths").TryGetProperty("/internal/status", out _)
        );
    }

    [Fact]
    public async Task Readiness_MigrationNotApplied_ReturnsUnavailableThenReady()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(
            HttpStatusCode.ServiceUnavailable,
            (await client.GetAsync("/health/ready")).StatusCode
        );

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BotDbContext>();
            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        using var secondScope = fixture.Factory.Services.CreateScope();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<BotDbContext>();
        Assert.Equal(10, (await secondDb.Database.GetAppliedMigrationsAsync()).Count());
    }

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

    [Fact]
    public async Task Questions_DirectAiClient_IsIdempotentAndReturnsValidatedAnswer()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
        var key = Guid.NewGuid();
        var input = new
        {
            idempotency_key = key,
            title = "Décision de test",
            question = "Quelle option choisir ?",
            context = "Deux options documentées.",
            references = new[]
            {
                new { label = "PR", url = "https://github.com/Rustkins/bot/pull/7" },
            },
        };
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/internal/questions", input)).StatusCode
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ServiceToken
        );
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/internal/questions", input)).StatusCode
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "test-ai-client-token-with-at-least-32-chars"
        );
        using var invalid = await client.PostAsJsonAsync(
            "/internal/questions",
            new
            {
                idempotency_key = Guid.NewGuid(),
                title = input.title,
                question = input.question,
                context = input.context,
                references = new[] { new { label = "unsafe", url = "http://example.com" } },
            }
        );
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var invalidProblem = await invalid.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal("invalid_question", invalidProblem?.ErrorCode);
        Assert.Contains("references[0].url", invalidProblem?.Errors?.Keys ?? Array.Empty<string>());
        using var bindingInvalid = await client.PostAsJsonAsync(
            "/internal/questions",
            new
            {
                idempotency_key = "not-a-guid",
                title = input.title,
                question = input.question,
                context = input.context,
                references = input.references,
            }
        );
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bindingInvalid.StatusCode);
        var bindingProblem = await bindingInvalid.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal("invalid_question", bindingProblem?.ErrorCode);
        Assert.NotEmpty(bindingProblem?.Errors ?? new Dictionary<string, string[]>());
        using var first = await client.PostAsJsonAsync("/internal/questions", input);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<QuestionResponse>();
        Assert.Equal("pending", created?.Status);
        Assert.Null(created?.DiscordThreadUrl);
        using var duplicate = await client.PostAsJsonAsync("/internal/questions", input);
        Assert.Equal(
            created?.QuestionId,
            (await duplicate.Content.ReadFromJsonAsync<QuestionResponse>())?.QuestionId
        );
        using var changed = await client.PostAsJsonAsync(
            "/internal/questions",
            new
            {
                idempotency_key = key,
                title = "Autre titre",
                question = input.question,
                context = input.context,
                references = input.references,
            }
        );
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BotDbContext>();
            Assert.Single(await db.AgentQuestions.ToListAsync());
            var store = scope.ServiceProvider.GetRequiredService<IQuestionStore>();
            await store.MarkPublishedAsync(
                created!.QuestionId,
                new QuestionMessageLocation(456, 124, 900, 901),
                default
            );
            var workflow = scope.ServiceProvider.GetRequiredService<QuestionWorkflow>();
            Assert.False(
                await workflow.AnswerAsync(
                    new AnswerSelection(456, 901, 902, "Décision", 200, 999),
                    default
                )
            );
            Assert.False(
                await workflow.AnswerAsync(
                    new AnswerSelection(456, 999, 902, "Décision", 200, 201),
                    default
                )
            );
            Assert.False(
                await workflow.AnswerAsync(
                    new AnswerSelection(456, 901, 902, "  ", 200, 201),
                    default
                )
            );
            Assert.True(
                await workflow.AnswerAsync(
                    new AnswerSelection(456, 901, 902, "Décision exacte", 200, 201),
                    default
                )
            );
            Assert.False(
                await workflow.AnswerAsync(
                    new AnswerSelection(456, 901, 903, "Autre", 200, 201),
                    default
                )
            );
            var audit = await db.AuditEvents.ToListAsync();
            Assert.Equal(5, audit.Count);
            Assert.Equal(1, audit.Count(row => row.Outcome == "accepted"));
            Assert.Equal(4, audit.Count(row => row.Outcome == "rejected"));
            Assert.All(audit, row => Assert.Equal("question.answer.validate", row.Action));
        }
        using var answered = await client.GetAsync($"/internal/questions/{created!.QuestionId}");
        var result = await answered.Content.ReadFromJsonAsync<QuestionResponse>();
        Assert.Equal("answered", result?.Status);
        Assert.Equal("Décision exacte", result?.Answer?.Content);
        Assert.Equal("https://discord.com/channels/456/901/902", result?.Answer?.DiscordMessageUrl);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "test-bob-ai-client-token-with-at-least-32-chars"
        );
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.GetAsync($"/internal/questions/{created.QuestionId}")).StatusCode
        );
    }

    [Fact]
    public async Task Questions_RateLimit_ReturnsExplicit429()
    {
        using var fixture = new TestHost(1);
        using var client = fixture.Factory.CreateClient();
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "test-ai-client-token-with-at-least-32-chars"
        );
        var input = new
        {
            idempotency_key = Guid.NewGuid(),
            title = "Test",
            question = "Une question ?",
            context = "Contexte",
            references = Array.Empty<object>(),
        };
        Assert.Equal(
            HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/internal/questions", input)).StatusCode
        );
        using var rejected = await client.PostAsJsonAsync("/internal/questions", input);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.NotNull(rejected.Headers.RetryAfter?.Delta);
        Assert.InRange(
            rejected.Headers.RetryAfter!.Delta!.Value,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromHours(1)
        );
        Assert.Equal(
            "rate_limited",
            (await rejected.Content.ReadFromJsonAsync<ProblemResponse>())?.ErrorCode
        );
    }

    private static IEnumerable<KeyValuePair<string, string?>> TestConfiguration(
        string connectionString,
        int maxQuestionsPerHour
    ) =>
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:BotDb"] = connectionString,
            ["Discord:BotToken"] =
                "MTIzNDU2Nzg5MDEyMzQ1Njc4.MTIzNDU2.abcdefghijklmnopqrstuvwxyz0123456789",
            ["Discord:EnableGateway"] = "false",
            ["InternalApi:ServiceToken"] = ServiceToken,
            ["InternalApi:Clients:0:GitHubLogin"] = "alice",
            ["InternalApi:Clients:0:Token"] = "test-ai-client-token-with-at-least-32-chars",
            ["InternalApi:Clients:1:GitHubLogin"] = "bob",
            ["InternalApi:Clients:1:Token"] = "test-bob-ai-client-token-with-at-least-32-chars",
            ["InternalApi:MaxQuestionsPerHour"] = maxQuestionsPerHour.ToString(),
            ["GitHub:AppId"] = "1",
            ["GitHub:InstallationId"] = "1",
            ["GitHub:PrivateKeyPath"] = "test.pem",
            ["GitHub:WebhookSecret"] = "test-webhook-secret",
            ["GitHub:AllowedRepositories:0"] = "Rustkins/bot",
            ["Discord:Channels:PullRequests"] = "123",
            ["Discord:Channels:AgentQuestions"] = "124",
            ["Discord:Channels:CiAlerts"] = "125",
            ["Discord:Channels:Infrastructure"] = "126",
            ["Discord:Channels:Activities"] = "127",
            ["Discord:GuildId"] = "456",
            ["Team:Users:0:DiscordId"] = "200",
            ["Team:Users:0:GitHubLogin"] = "alice",
            ["Team:Users:1:DiscordId"] = "201",
            ["Team:Users:1:GitHubLogin"] = "bob",
            ["Team:Users:2:DiscordId"] = "202",
            ["Team:Users:2:GitHubLogin"] = "charlie",
        };

    private sealed record ProblemResponse(
        string ErrorCode,
        IReadOnlyDictionary<string, string[]>? Errors = null
    );

    private sealed class TestHost : IDisposable
    {
        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"rustkins-bot-{Guid.NewGuid():N}.db"
        );

        public WebApplicationFactory<Program> Factory { get; }

        public TestHost(int maxQuestionsPerHour = 20)
        {
            Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration(
                    (_, config) =>
                        config.AddInMemoryCollection(
                            TestConfiguration($"Data Source={_databasePath}", maxQuestionsPerHour)
                        )
                );
                builder.ConfigureTestServices(services =>
                {
                    var gateway = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType?.FullName
                            == "NetCord.Hosting.Gateway.GatewayClientHostedService"
                    );
                    services.Remove(gateway);
                    var worker = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType
                            == typeof(RustkinsDiscordBot.Api.PullRequests.PullRequestWorker)
                    );
                    services.Remove(worker);
                    var questionWorker = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType
                            == typeof(RustkinsDiscordBot.Api.Questions.QuestionWorker)
                    );
                    services.Remove(questionWorker);
                    var workflowWorker = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType
                            == typeof(RustkinsDiscordBot.Api.ContinuousIntegration.WorkflowWorker)
                    );
                    services.Remove(workflowWorker);
                    var monitoringWorker = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType
                            == typeof(RustkinsDiscordBot.Api.Monitoring.MonitoringWorker)
                    );
                    services.Remove(monitoringWorker);
                    var retentionWorker = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType
                            == typeof(RustkinsDiscordBot.Api.Retention.RetentionWorker)
                    );
                    services.Remove(retentionWorker);
                    var activityWorker = services.Single(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType
                            == typeof(RustkinsDiscordBot.Api.Activities.ActivityDigestWorker)
                    );
                    services.Remove(activityWorker);
                });
            });
        }

        public void Dispose()
        {
            Factory.Dispose();
            SqliteConnection.ClearAllPools();
            if (File.Exists(_databasePath))
                File.Delete(_databasePath);
        }
    }
}
