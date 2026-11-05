using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Questions;

namespace RustkinsDiscordBot.UnitTests;

public sealed class QuestionCommandRegistrarTests
{
    [Fact]
    public async Task GatewayDisabled_DoesNotCallDiscord()
    {
        var registrar = new QuestionCommandRegistrar(
            null!,
            Options.Create(new DiscordOptions { EnableGateway = false }),
            TestLogger<QuestionCommandRegistrar>.Instance
        );

        await registrar.StartAsync(default);
        await registrar.StopAsync(default);
    }
}
