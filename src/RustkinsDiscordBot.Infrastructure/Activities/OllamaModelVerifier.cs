using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace RustkinsDiscordBot.Infrastructure.Activities;

public sealed class OllamaModelVerifier(HttpClient client)
{
    public const string DigestPrefix = "sha256:";

    public async Task VerifyAsync(
        string model,
        string expectedDigest,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var normalizedExpectedDigest = NormalizeDigest(expectedDigest);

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
                $"Ollama did not list the expected model '{model}'."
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

    public static bool IsValidDigest(string? value)
    {
        try
        {
            _ = NormalizeDigest(value ?? string.Empty);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static string NormalizeDigest(string value)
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
