using System.Globalization;
using System.Text;
using System.Text.Json;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Infrastructure.Activities;

internal static class ActivityFrontmatterParser
{
    public static ProjectActivity Parse(string markdown, string path)
    {
        using var reader = new StringReader(markdown);
        if (reader.ReadLine()?.Trim().TrimStart('\uFEFF') != "---")
            throw Invalid(path, "the YAML frontmatter opening delimiter is missing");

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string? line;
        var closed = false;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Trim() == "---")
            {
                closed = true;
                break;
            }
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                continue;
            var separator = line.IndexOf(':');
            if (separator <= 0)
                continue;
            var key = line[..separator].Trim();
            values[key] = ParseScalar(line[(separator + 1)..].Trim(), path, key);
        }
        if (!closed)
            throw Invalid(path, "the YAML frontmatter closing delimiter is missing");

        var id = Required(values, "id", path);
        var profile = Required(values, "profile", path);
        var title = Required(values, "title", path);
        var type = ParseType(Required(values, "type", path), path);
        var status = ParseStatus(Required(values, "status", path), path);
        if (
            !DateTimeOffset.TryParse(
                Required(values, "updated_at", path),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var updatedAt
            )
        )
            throw Invalid(path, "updated_at is not an ISO 8601 timestamp");
        var sections = ReadSections(reader);
        return new ProjectActivity(id, profile, title, type, status, updatedAt)
        {
            Summary = Section(sections, "Résumé"),
            Journal = Section(sections, "Journal"),
            Blockers = Section(sections, "Blocages et dépendances"),
            Result = Section(sections, "Résultat et vérifications"),
        };
    }

    private static IReadOnlyDictionary<string, string> ReadSections(StringReader reader)
    {
        var sections = new Dictionary<string, StringBuilder>(StringComparer.OrdinalIgnoreCase);
        StringBuilder? current = null;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                var name = line[3..].Trim();
                if (!sections.TryGetValue(name, out current))
                {
                    current = new StringBuilder();
                    sections[name] = current;
                }
                continue;
            }
            if (current is not null)
                current.AppendLine(line);
        }
        return sections.ToDictionary(
            section => section.Key,
            section => section.Value.ToString().Trim(),
            StringComparer.OrdinalIgnoreCase
        );
    }

    private static string Section(IReadOnlyDictionary<string, string> sections, string name) =>
        sections.TryGetValue(name, out var content) ? content : "";

    private static string ParseScalar(string value, string path, string key)
    {
        try
        {
            if (value.StartsWith('"'))
                return JsonSerializer.Deserialize<string>(value)
                    ?? throw Invalid(path, $"{key} cannot be null");
            if (value.StartsWith('\''))
            {
                if (value.Length < 2 || !value.EndsWith('\''))
                    throw Invalid(path, $"{key} has an unterminated quoted value");
                return value[1..^1].Replace("''", "'", StringComparison.Ordinal);
            }
            var comment = value.IndexOf(" #", StringComparison.Ordinal);
            return (comment >= 0 ? value[..comment] : value).Trim();
        }
        catch (JsonException exception)
        {
            throw Invalid(path, $"{key} has an invalid quoted value", exception);
        }
    }

    private static string Required(
        IReadOnlyDictionary<string, string> values,
        string key,
        string path
    )
    {
        if (!values.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            throw Invalid(path, $"{key} is required");
        return value;
    }

    private static ActivityType ParseType(string value, string path)
    {
        try
        {
            return ActivityTypeValues.Parse(value);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw Invalid(path, $"unknown activity type '{value}'", exception);
        }
    }

    private static ActivityStatus ParseStatus(string value, string path)
    {
        try
        {
            return ActivityStatusValues.Parse(value);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw Invalid(path, $"unknown activity status '{value}'", exception);
        }
    }

    private static InvalidOperationException Invalid(
        string path,
        string reason,
        Exception? innerException = null
    ) => new($"Invalid activity '{path}': {reason}.", innerException);
}
