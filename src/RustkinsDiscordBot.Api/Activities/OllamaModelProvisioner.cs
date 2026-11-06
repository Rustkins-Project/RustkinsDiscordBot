using System.Net.Http.Json;
using RustkinsDiscordBot.Infrastructure.Activities;

namespace RustkinsDiscordBot.Api.Activities;

internal sealed class OllamaModelProvisioner(HttpClient client)
{
    public async Task PullAndVerifyAsync(
        string model,
        string expectedDigest,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        _ = OllamaModelVerifier.NormalizeDigest(expectedDigest);

        using var pullResponse = await client.PostAsJsonAsync(
            "api/pull",
            new { model, stream = false },
            cancellationToken
        );
        pullResponse.EnsureSuccessStatusCode();
        await new OllamaModelVerifier(client).VerifyAsync(model, expectedDigest, cancellationToken);
    }

    public static async Task<int> RunAsync(HttpMessageHandler? handler = null)
    {
        try
        {
            var host = Environment.GetEnvironmentVariable("OLLAMA_HOST") ?? "http://ollama:11434";
            var model = RequireEnvironmentVariable("OLLAMA_MODEL");
            var expectedDigest = RequireEnvironmentVariable("OLLAMA_MODEL_DIGEST");
            var baseAddress = new Uri($"{host.TrimEnd('/')}/", UriKind.Absolute);

            using var client = handler is null
                ? new HttpClient()
                : new HttpClient(handler, disposeHandler: false);
            client.BaseAddress = baseAddress;
            client.Timeout = TimeSpan.FromMinutes(30);

            await new OllamaModelProvisioner(client).PullAndVerifyAsync(model, expectedDigest);
            Console.WriteLine(
                $"Ollama model '{model}' is ready with digest "
                    + $"'{OllamaModelVerifier.DigestPrefix}{OllamaModelVerifier.NormalizeDigest(expectedDigest)}'."
            );
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Ollama model provisioning failed: {exception.Message}");
            return 1;
        }
    }

    private static string RequireEnvironmentVariable(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"Environment variable '{name}' is required.");
}
