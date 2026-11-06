using System.Net;
using System.Text;
using RustkinsDiscordBot.Api.Activities;

namespace RustkinsDiscordBot.UnitTests.Activities;

public sealed class OllamaModelProvisionerTests
{
    private const string ExpectedDigest =
        "359d7dd4bcdab3d86b87d73ac27966f4dbb9f5efdfcc75d34a8764a09474fae7";

    [Fact]
    public async Task PullAndVerifyAsync_MatchingModel_Completes()
    {
        using var handler = new OllamaHandler(ExpectedDigest);
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ollama:11434/"),
        };

        await new OllamaModelProvisioner(client).PullAndVerifyAsync(
            "qwen3:4b",
            $"sha256:{ExpectedDigest}"
        );

        Assert.Equal(["POST api/pull", "GET api/tags"], handler.Requests);
        Assert.Contains("\"model\":\"qwen3:4b\"", handler.PullBody, StringComparison.Ordinal);
        Assert.Contains("\"stream\":false", handler.PullBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PullAndVerifyAsync_DigestMismatch_Throws()
    {
        using var handler = new OllamaHandler(new string('a', 64));
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ollama:11434/"),
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OllamaModelProvisioner(client).PullAndVerifyAsync("qwen3:4b", ExpectedDigest)
        );

        Assert.Contains("expected", exception.Message, StringComparison.Ordinal);
        Assert.Contains(ExpectedDigest, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PullAndVerifyAsync_ModelMissing_Throws()
    {
        using var handler = new OllamaHandler(ExpectedDigest, "other:latest");
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ollama:11434/"),
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OllamaModelProvisioner(client).PullAndVerifyAsync("qwen3:4b", ExpectedDigest)
        );

        Assert.Contains("did not list", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PullAndVerifyAsync_InvalidExpectedDigest_RejectsBeforePull()
    {
        using var handler = new OllamaHandler(ExpectedDigest);
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ollama:11434/"),
        };

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new OllamaModelProvisioner(client).PullAndVerifyAsync("qwen3:4b", "floating")
        );

        Assert.Empty(handler.Requests);
    }

    private sealed class OllamaHandler(string digest, string model = "qwen3:4b")
        : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public string PullBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery.TrimStart('/')}");
            if (request.Method == HttpMethod.Post)
            {
                PullBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                return JsonResponse("{\"status\":\"success\"}");
            }

            return JsonResponse(
                $$"""
                {"models":[{"name":"{{model}}","model":"{{model}}","digest":"{{digest}}"}]}
                """
            );
        }

        private static HttpResponseMessage JsonResponse(string json) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
    }
}
