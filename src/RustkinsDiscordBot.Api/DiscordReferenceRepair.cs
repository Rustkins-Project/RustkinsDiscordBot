using System.Net;
using NetCord.Rest;

namespace RustkinsDiscordBot.Api;

internal static class DiscordReferenceRepair
{
    private const int UnknownChannel = 10003;
    private const int UnknownMessage = 10008;

    public static async Task<T> RecoverAsync<T>(Func<Task<T>> useReference, Func<Task<T>> repair)
    {
        try
        {
            return await useReference();
        }
        catch (RestException exception) when (IsMissing(exception))
        {
            return await repair();
        }
    }

    internal static bool IsMissing(RestException exception) =>
        exception.StatusCode == HttpStatusCode.NotFound
        && exception.Error?.Code is UnknownChannel or UnknownMessage;
}
