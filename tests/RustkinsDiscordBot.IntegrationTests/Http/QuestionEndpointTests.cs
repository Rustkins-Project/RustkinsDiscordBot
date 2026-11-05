using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Api.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Infrastructure;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class QuestionEndpointTests
{
    private const string ServiceToken = TestHost.ServiceToken;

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
}
