using RustkinsDiscordBot.Api.Discord;

namespace RustkinsDiscordBot.UnitTests;

public sealed class ForumPostNameTests
{
    [Fact]
    public void LongTitle_KeepsMarkerAndValidUnicodeWithinLimit()
    {
        var marker = "[rustkins-question:0123456789abcdef0123456789abcdef]";
        var title = new string('a', 50) + "🦀" + new string('b', 100);

        var name = ForumPostName.WithMarker(title, marker);

        Assert.True(name.Length <= 100);
        Assert.EndsWith(marker, name);
        _ = new System.Text.UnicodeEncoding(false, false, true).GetBytes(name);
    }
}
