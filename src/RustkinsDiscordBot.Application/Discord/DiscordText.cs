using System.Globalization;
using System.Text;

namespace RustkinsDiscordBot.Application.Discord;

public static class DiscordText
{
    public static string SanitizeWithoutEmoji(string value, int maximum = int.MaxValue)
    {
        var plain = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (
                Rune.GetUnicodeCategory(rune)
                    is UnicodeCategory.OtherSymbol
                        or UnicodeCategory.ModifierSymbol
                || rune.Value is 0xFE0F or 0x200D or 0x20E3
            )
                continue;
            plain.Append(rune.ToString());
        }
        return Sanitize(plain.ToString(), maximum);
    }

    public static string Sanitize(string value, int maximum = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximum);
        var escaped = EscapeMarkdown(value);
        if (escaped.Length <= maximum)
            return escaped;
        if (maximum == 0)
            return string.Empty;

        const string suffix = "…";
        var limit = maximum - suffix.Length;
        var builder = new StringBuilder(maximum);
        var elements = StringInfo.GetTextElementEnumerator(value);
        while (elements.MoveNext())
        {
            var escapedElement = EscapeMarkdown(elements.GetTextElement());
            if (builder.Length + escapedElement.Length > limit)
                break;
            builder.Append(escapedElement);
        }
        return builder.Append(suffix).ToString();
    }

    public static string Truncate(string value, int maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximum);
        if (value.Length <= maximum)
            return value;

        var builder = new StringBuilder(maximum);
        var elements = StringInfo.GetTextElementEnumerator(value);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            if (builder.Length + element.Length > maximum)
                break;
            builder.Append(element);
        }
        return builder.ToString();
    }

    private static string EscapeMarkdown(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character == '@')
            {
                builder.Append("@\u200b");
                continue;
            }
            if (
                character
                is '\\'
                    or '*'
                    or '_'
                    or '~'
                    or '`'
                    or '>'
                    or '|'
                    or '['
                    or ']'
                    or '('
                    or ')'
                    or '#'
            )
                builder.Append('\\');
            builder.Append(character);
        }
        return builder.ToString();
    }
}
