using System.Net;
using NetCord.Rest;
using RustkinsDiscordBot.Api;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordReferenceRepairTests
{
    [Fact]
    public async Task DeletedMessage_RecreatesAndReturnsNewReference()
    {
        var repaired = false;

        var result = await DiscordReferenceRepair.RecoverAsync(
            () => Task.FromException<string>(Missing(10008, "Unknown Message")),
            () =>
            {
                repaired = true;
                return Task.FromResult("new-message");
            }
        );

        Assert.True(repaired);
        Assert.Equal("new-message", result);
    }

    [Fact]
    public async Task DeletedOrChangedChannel_RecreatesInConfiguredChannel()
    {
        var repaired = false;

        var result = await DiscordReferenceRepair.RecoverAsync(
            () => Task.FromException<ulong>(Missing(10003, "Unknown Channel")),
            () =>
            {
                repaired = true;
                return Task.FromResult<ulong>(456);
            }
        );

        Assert.True(repaired);
        Assert.Equal((ulong)456, result);
    }

    [Fact]
    public async Task TemporaryPermissionLoss_DoesNotInvalidateReference()
    {
        var repaired = false;
        var forbidden = new RestException(
            HttpStatusCode.Forbidden,
            "Forbidden",
            new RestError(50013, "Missing Permissions", null)
        );

        var thrown = await Assert.ThrowsAsync<RestException>(() =>
            DiscordReferenceRepair.RecoverAsync(
                () => Task.FromException<string>(forbidden),
                () =>
                {
                    repaired = true;
                    return Task.FromResult("new-message");
                }
            )
        );

        Assert.Same(forbidden, thrown);
        Assert.False(repaired);
    }

    private static RestException Missing(int code, string message) =>
        new(HttpStatusCode.NotFound, "Not Found", new RestError(code, message, null));
}
