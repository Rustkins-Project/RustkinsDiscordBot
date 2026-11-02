using Microsoft.Extensions.Options;
using NetCord;
using NetCord.Hosting.Gateway;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.Questions;

using RustkinsDiscordBot.Application.Questions.Models;

namespace RustkinsDiscordBot.Api.Questions;

public sealed class AnswerInteractionHandler(
    IServiceScopeFactory scopes,
    IOptions<DiscordOptions> options,
    ILogger<AnswerInteractionHandler> logger
) : IInteractionCreateGatewayHandler
{
    public async ValueTask HandleAsync(Interaction interaction)
    {
        if (
            interaction is not MessageCommandInteraction command
            || command.Data.Name != QuestionCommandRegistrar.CommandName
        )
            return;
        await command.SendResponseAsync(
            InteractionCallback.DeferredMessage(MessageFlags.Ephemeral)
        );
        try
        {
            var target = command.Data.TargetMessage;
            if (command.GuildId != options.Value.GuildId || command.Channel.Id != target.ChannelId)
            {
                await command.ModifyResponseAsync(message =>
                    message.WithContent("Ce message n'appartient pas à une question de ce serveur.")
                );
                return;
            }
            await using var scope = scopes.CreateAsyncScope();
            var workflow = scope.ServiceProvider.GetRequiredService<QuestionWorkflow>();
            var accepted = await workflow.AnswerAsync(
                new AnswerSelection(
                    options.Value.GuildId,
                    target.ChannelId,
                    target.Id,
                    target.Content,
                    target.Author.Id,
                    command.User.Id
                ),
                CancellationToken.None
            );
            await command.ModifyResponseAsync(message =>
                message.WithContent(
                    accepted
                        ? "Réponse validée. Le bot met à jour la question."
                        : "Validation refusée : question absente, déjà répondue, réponse vide ou accès non autorisé."
                )
            );
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Question answer interaction failed");
            await command.ModifyResponseAsync(message =>
                message.WithContent("La validation a échoué. Réessayez plus tard.")
            );
        }
    }
}
