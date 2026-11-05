using System.Net;
using RustkinsDiscordBot.Api.Http;

namespace RustkinsDiscordBot.UnitTests;

public sealed class ContainerHealthCheckTests
{
    [Fact]
    public async Task ReadyEndpointSuccess_ReturnsZero()
    {
        using var handler = new StubHandler(HttpStatusCode.OK);

        Assert.Equal(0, await ContainerHealthCheck.RunAsync(handler));
        Assert.Equal(new Uri("http://127.0.0.1:8080/health/ready"), handler.RequestUri);
    }

    [Fact]
    public async Task ReadyEndpointFailure_ReturnsOne()
    {
        using var handler = new StubHandler(HttpStatusCode.ServiceUnavailable);

        Assert.Equal(1, await ContainerHealthCheck.RunAsync(handler));
    }

    private sealed class StubHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(statusCode));
        }
    }
}
