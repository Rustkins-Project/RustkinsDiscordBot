namespace RustkinsDiscordBot.Api.Http;

internal static class ContainerHealthCheck
{
    private static readonly Uri ReadinessUri = new("http://127.0.0.1:8080/health/ready");

    public static async Task<int> RunAsync(HttpMessageHandler? handler = null)
    {
        try
        {
            using var client = handler is null
                ? new HttpClient()
                : new HttpClient(handler, disposeHandler: false);
            client.Timeout = TimeSpan.FromSeconds(4);
            using var response = await client.GetAsync(ReadinessUri);
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception)
        {
            return 1;
        }
    }
}
