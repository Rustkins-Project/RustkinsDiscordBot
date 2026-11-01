using System.Text;
using Microsoft.Extensions.Options;
using NetCord;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Api.Questions;

public sealed class DiscordQuestionMessages(RestClient client, IOptions<DiscordOptions> options)
    : IQuestionMessages
{
    public async Task<QuestionMessageLocation> PublishAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.AgentQuestions;
        var marker = QuestionMarker(question.Id);
        var bot = await client.GetCurrentUserAsync(cancellationToken: cancellationToken);
        ulong? messageId = null;
        await foreach (var message in client.GetMessagesAsync(channelId))
        {
            if (
                message.Author.Id != bot.Id
                || !message.Content.EndsWith(marker, StringComparison.Ordinal)
            )
                continue;
            messageId = message.Id;
            break;
        }
        if (messageId is null)
        {
            var sent = await client.SendMessageAsync(
                channelId,
                new MessageProperties()
                    .WithContent(Format(question))
                    .WithAllowedMentions(AllowedMentionsProperties.None),
                cancellationToken: cancellationToken
            );
            messageId = sent.Id;
        }

        GuildThread thread;
        try
        {
            thread = await client.CreateGuildThreadAsync(
                channelId,
                messageId.Value,
                new GuildThreadFromMessageProperties(
                    question.Title[..Math.Min(question.Title.Length, 90)]
                ),
                cancellationToken: cancellationToken
            );
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            var existing = await client.GetChannelAsync(
                messageId.Value,
                cancellationToken: cancellationToken
            );
            if (existing is not GuildThread recovered || recovered.ParentId != channelId)
                throw;
            thread = recovered;
        }
        return new QuestionMessageLocation(
            options.Value.GuildId,
            channelId,
            messageId.Value,
            thread.Id
        );
    }

    public async Task NotifyAnsweredAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    )
    {
        if (
            question.ChannelId is not ulong channelId
            || question.MessageId is not ulong messageId
            || question.ThreadId is not ulong threadId
            || question.Answer is null
        )
            throw new InvalidOperationException("Answered question has no Discord location.");
        await client.ModifyMessageAsync(
            channelId,
            messageId,
            message =>
                message
                    .WithContent(Format(question))
                    .WithAllowedMentions(AllowedMentionsProperties.None),
            cancellationToken: cancellationToken
        );
        var marker = AnswerMarker(question.Id);
        var bot = await client.GetCurrentUserAsync(cancellationToken: cancellationToken);
        await foreach (var message in client.GetMessagesAsync(threadId))
            if (
                message.Author.Id == bot.Id
                && message.Content.EndsWith(marker, StringComparison.Ordinal)
            )
                return;
        await client.SendMessageAsync(
            threadId,
            new MessageProperties()
                .WithContent(
                    $"Réponse validée par <@{question.Answer.ValidatedByDiscordId}>. {marker}"
                )
                .WithAllowedMentions(AllowedMentionsProperties.None),
            cancellationToken: cancellationToken
        );
    }

    public static string Format(TeamQuestion question)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"**Question {question.Id}: {Safe(question.Title)}**");
        builder.AppendLine(
            $"Demandée par {Safe(question.RequestedBy)} · Statut : {question.Status}"
        );
        builder.AppendLine($"Question : {Safe(question.Question)}");
        builder.AppendLine($"Contexte : {Safe(question.Context)}");
        foreach (var reference in question.References)
            builder.AppendLine($"{Safe(reference.Label)} : {reference.Url}");
        if (question.Answer is not null)
            builder.AppendLine($"Réponse validée : {Safe(question.Answer.Content)}");
        var marker = QuestionMarker(question.Id);
        var visible = builder.ToString();
        return visible[..Math.Min(visible.Length, 1900 - marker.Length)] + marker;
    }

    private static string Safe(string value) => value.Replace("@", "@​", StringComparison.Ordinal);

    private static string QuestionMarker(Guid id) => $"[rustkins-question:{id:N}]";

    private static string AnswerMarker(Guid id) => $"[rustkins-question-answer:{id:N}]";
}
