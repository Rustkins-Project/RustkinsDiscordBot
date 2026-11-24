namespace RustkinsDiscordBot.Api.Discord;

internal static class ForumPostName
{
    public static string WithMarker(string title, string marker)
    {
        const int maximum = 100;
        var cleanTitle = title.Replace('\r', ' ').Replace('\n', ' ').Trim();
        var available = maximum - marker.Length - 1;
        if (available <= 0)
            throw new ArgumentException("Forum post marker is too long.", nameof(marker));
        if (cleanTitle.Length > available)
        {
            var length = available;
            if (char.IsHighSurrogate(cleanTitle[length - 1]))
                length--;
            cleanTitle = cleanTitle[..length].TrimEnd();
        }
        return string.IsNullOrEmpty(cleanTitle) ? marker : $"{cleanTitle} {marker}";
    }
}
