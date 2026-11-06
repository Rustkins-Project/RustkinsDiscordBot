using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace RustkinsDiscordBot.Api.Activities;

internal sealed class OllamaModelProvisioner(HttpClient client)
{
    private const string DigestPrefix = "sha256:";

    public async Task PullAndVerifyAsync(
        string model,
        string expectedDigest,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var normalizedExpectedDigest = NormalizeDigest(expectedDigest);

        using var pullResponse = await client.PostAsJsonAsync(
            "api/pull",
            new { model, stream = false },
            cancellationToken
        );
        pullResponse.EnsureSuccessStatusCode();

        using var tagsResponse = await client.GetAsync("api/tags", cancellationToken);
        tagsResponse.EnsureSuccessStatusCode();

        var tags = await tagsResponse.Content.ReadFromJsonAsync<OllamaTagsResponse>(
            cancellationToken
        );
        var installedModel = tags?.Models?.SingleOrDefault(candidate =>
            string.Equals(candidate.Name, model, StringComparison.Ordinal)
            || string.Equals(candidate.Model, model, StringComparison.Ordinal)
        );
        if (installedModel is null)
        {
            throw new InvalidOperationException(
                $"Ollama did not list the expected model '{model}' after pulling it."
            );
        }

        var installedDigest = NormalizeDigest(installedModel.Digest);
        if (!string.Equals(installedDigest, normalizedExpectedDigest, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Ollama model '{model}' has digest '{DigestPrefix}{installedDigest}', "
                    + $"expected '{DigestPrefix}{normalizedExpectedDigest}'."
            );
        }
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
                $"Ollama model '{model}' is ready with digest '{DigestPrefix}{NormalizeDigest(expectedDigest)}'."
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

    private static string NormalizeDigest(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var digest = value.StartsWith(DigestPrefix, StringComparison.OrdinalIgnoreCase)
            ? value[DigestPrefix.Length..]
            : value;

        if (digest.Length != 64 || digest.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new ArgumentException(
                "An Ollama model digest must contain exactly 64 hexadecimal characters.",
                nameof(value)
            );
        }

        return digest.ToLowerInvariant();
    }

    private sealed record OllamaTagsResponse(
        [property: JsonPropertyName("models")] IReadOnlyList<OllamaModel>? Models
    );

    private sealed record OllamaModel(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("model")] string? Model,
        [property: JsonPropertyName("digest")] string Digest
    );
}
