using System.Net;
using System.Text;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Discord;

namespace RustkinsDiscordBot.UnitTests;

public sealed class NetCordDiscordRestClientTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ModifyMessage_UnarchivesThreadOnlyWhenNeeded(bool archived)
    {
        var handler = new RecordingRequestHandler(archived);
        using var rest = new RestClient(new RestClientConfiguration { RequestHandler = handler });
        var client = new NetCordDiscordRestClient(rest);

        await client.ModifyMessageAsync(123, 123, "updated", [], default);

        Assert.Equal(
            archived
                ? ["GET /channels/123", "PATCH /channels/123", "PATCH /channels/123/messages/123"]
                : ["GET /channels/123", "PATCH /channels/123/messages/123"],
            handler.Requests.Select(request => $"{request.Method} {request.Path}")
        );
        if (archived)
            Assert.Contains("\"archived\":false", handler.Requests[1].Body);
    }

    private sealed class RecordingRequestHandler(bool archived) : IRestRequestHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        public void AddDefaultHeader(string name, IEnumerable<string> values) { }

        public async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken = default
        )
        {
            var path = request.RequestUri!.AbsolutePath;
            path = path[path.IndexOf("/channels/", StringComparison.Ordinal)..];
            var body = request.Content is null
                ? ""
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method.Method, path, body));
            var response = (request.Method.Method, path) switch
            {
                ("GET", "/channels/123") => ThreadJson(archived),
                ("PATCH", "/channels/123") => ThreadJson(false),
                ("PATCH", "/channels/123/messages/123") => MessageJson,
                _ => throw new InvalidOperationException(
                    $"Unexpected REST request: {request.Method} {path}"
                ),
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            };
        }

        public void Dispose() { }

        private static string ThreadJson(bool archived) =>
            $$"""
                {"id":"123","type":11,"guild_id":"1","parent_id":"10","owner_id":"42","name":"Question","thread_metadata":{"archived":{{archived.ToString().ToLowerInvariant()}},"auto_archive_duration":1440,"archive_timestamp":"2026-11-25T08:00:00Z","locked":false},"message_count":0,"member_count":0,"rate_limit_per_user":0,"total_message_sent":1}
                """;

        private const string MessageJson = """
            {"id":"123","channel_id":"123","guild_id":"1","author":{"id":"42","username":"bot","discriminator":"0000","avatar":null},"content":"updated","timestamp":"2026-11-25T08:00:00Z","edited_timestamp":null,"tts":false,"mention_everyone":false,"mentions":[],"mention_roles":[],"attachments":[],"embeds":[],"pinned":false,"type":0}
            """;
    }

    private sealed record RecordedRequest(string Method, string Path, string Body);
}
