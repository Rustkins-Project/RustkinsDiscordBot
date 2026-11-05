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
        if (interaction is not MessageCommandInteraction command)
            return;
        await HandleAsync(new NetCordAnswerInteraction(command));
    }

    internal async ValueTask HandleAsync(IAnswerInteraction command)
    {
        if (command.Name != QuestionCommandRegistrar.CommandName)
            return;
        await command.DeferAsync();
        try
        {
            if (
                command.GuildId != options.Value.GuildId
                || command.ChannelId != command.TargetChannelId
            )
            {
                await command.RespondAsync(
                    "Ce message n'appartient pas à une question de ce serveur."
                );
                return;
            }
            await using var scope = scopes.CreateAsyncScope();
            var workflow = scope.ServiceProvider.GetRequiredService<QuestionWorkflow>();
            var accepted = await workflow.AnswerAsync(
                new AnswerSelection(
                    options.Value.GuildId,
                    command.TargetChannelId,
                    command.TargetMessageId,
                    command.TargetContent,
                    command.TargetAuthorId,
                    command.UserId
                ),
                CancellationToken.None
            );
            await command.RespondAsync(
                accepted
                    ? "Réponse validée. Le bot met à jour la question."
                    : "Validation refusée : question absente, déjà répondue, réponse vide ou accès non autorisé."
            );
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Question answer interaction failed");
            await command.RespondAsync("La validation a échoué. Réessayez plus tard.");
        }
    }
}

internal interface IAnswerInteraction
{
    string Name { get; }
    ulong? GuildId { get; }
    ulong ChannelId { get; }
    ulong TargetChannelId { get; }
    ulong TargetMessageId { get; }
    string TargetContent { get; }
    ulong TargetAuthorId { get; }
    ulong UserId { get; }
    ValueTask DeferAsync();
    ValueTask RespondAsync(string content);
}

internal sealed class NetCordAnswerInteraction(MessageCommandInteraction command)
    : IAnswerInteraction
{
    public string Name => command.Data.Name;
    public ulong? GuildId => command.GuildId;
    public ulong ChannelId => command.Channel.Id;
    public ulong TargetChannelId => command.Data.TargetMessage.ChannelId;
    public ulong TargetMessageId => command.Data.TargetMessage.Id;
    public string TargetContent => command.Data.TargetMessage.Content;
    public ulong TargetAuthorId => command.Data.TargetMessage.Author.Id;
    public ulong UserId => command.User.Id;

    public async ValueTask DeferAsync() =>
        await command.SendResponseAsync(
            InteractionCallback.DeferredMessage(MessageFlags.Ephemeral)
        );

    public async ValueTask RespondAsync(string content) =>
        await command.ModifyResponseAsync(message => message.WithContent(content));
}
