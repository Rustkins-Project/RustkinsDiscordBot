using Microsoft.Extensions.Options;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;

namespace RustkinsDiscordBot.Api.Questions;

public sealed class QuestionCommandRegistrar(
    RestClient client,
    IOptions<DiscordOptions> options,
    ILogger<QuestionCommandRegistrar> logger
) : BackgroundService
{
    public const string CommandName = "Valider comme réponse";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.EnableGateway)
            return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var application = await client.GetCurrentBotApplicationInformationAsync(
                    cancellationToken: stoppingToken
                );
                await client.CreateGuildApplicationCommandAsync(
                    application.Id,
                    options.Value.GuildId,
                    new MessageCommandProperties(CommandName),
                    cancellationToken: stoppingToken
                );
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Question context command registration failed");
                await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
            }
        }
    }
}
