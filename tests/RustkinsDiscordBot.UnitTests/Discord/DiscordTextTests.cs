using System.Text;
using RustkinsDiscordBot.Application.Discord;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordTextTests
{
    [Fact]
    public void Sanitize_EscapesUntrustedMarkdownMentionsAndSpoilers()
    {
        var result = DiscordText.Sanitize(
            "`code` **bold** ||spoiler|| [link](https://example.com) @everyone"
        );

        Assert.Contains("\\`code\\`", result);
        Assert.Contains("\\*\\*bold\\*\\*", result);
        Assert.Contains("\\|\\|spoiler\\|\\|", result);
        Assert.Contains("\\[link\\]\\(https://example.com\\)", result);
        Assert.Contains("@\u200beveryone", result);
    }

    [Fact]
    public void Sanitize_TruncatesAtGraphemeBoundaryWithinLimit()
    {
        var result = DiscordText.Sanitize("12345678😀", 9);

        Assert.Equal("12345678…", result);
        Assert.Equal(9, result.Length);
        Assert.DoesNotContain(result.EnumerateRunes(), rune => rune == Rune.ReplacementChar);
    }

    [Fact]
    public void Truncate_DoesNotSplitEmojiOrCombiningSequence()
    {
        var result = DiscordText.Truncate("abc😀e\u0301z", 7);

        Assert.Equal("abc😀e\u0301", result);
        Assert.DoesNotContain(result.EnumerateRunes(), rune => rune == Rune.ReplacementChar);
    }
}
