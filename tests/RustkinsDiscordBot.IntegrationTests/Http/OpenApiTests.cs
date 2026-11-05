using System.Net;
using System.Text.Json;

namespace RustkinsDiscordBot.IntegrationTests;

public sealed class OpenApiTests
{
    [Fact]
    public async Task OpenApi_DevelopmentDocument_DescribesInternalStatus()
    {
        using var fixture = new TestHost();
        using var client = fixture.Factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(
            document.RootElement.GetProperty("paths").TryGetProperty("/internal/status", out _)
        );
    }
}
