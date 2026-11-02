using System.Text;
using Microsoft.Extensions.Options;
using NetCord;
using NetCord.Rest;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Domain.Questions;

using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;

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
        await PublishFullQuestionAsync(question, thread.Id, bot.Id, cancellationToken);
        return new QuestionMessageLocation(
            options.Value.GuildId,
            channelId,
            messageId.Value,
            thread.Id
        );
    }

    private async Task PublishFullQuestionAsync(
        TeamQuestion question,
        ulong threadId,
        ulong botId,
        CancellationToken cancellationToken
    )
    {
        var parts = FormatThreadParts(question);
        if (parts.Count == 0)
            return;
        var existing = new List<string>();
        await foreach (var message in client.GetMessagesAsync(threadId))
            if (message.Author.Id == botId)
                existing.Add(message.Content);
        for (var index = 0; index < parts.Count; index++)
        {
            var marker = QuestionPartMarker(question.Id, index);
            if (existing.Any(content => content.EndsWith(marker, StringComparison.Ordinal)))
                continue;
            await client.SendMessageAsync(
                threadId,
                new MessageProperties()
                    .WithContent(parts[index])
                    .WithAllowedMentions(AllowedMentionsProperties.None),
                cancellationToken: cancellationToken
            );
        }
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
        var visible = FormatFullQuestion(question);
        if (question.Answer is not null)
            visible += $"Réponse validée : {Safe(question.Answer.Content)}\n";
        var marker = QuestionMarker(question.Id);
        var length = Math.Min(visible.Length, 1900 - marker.Length);
        if (length < visible.Length && char.IsHighSurrogate(visible[length - 1]))
            length--;
        return visible[..length] + marker;
    }

    public static IReadOnlyList<string> FormatThreadParts(TeamQuestion question)
    {
        var full = FormatFullQuestion(question);
        if (full.Length <= 1900 - QuestionMarker(question.Id).Length)
            return [];
        var chunks = new List<string>();
        for (var offset = 0; offset < full.Length; )
        {
            var length = Math.Min(1800, full.Length - offset);
            if (offset + length < full.Length && char.IsHighSurrogate(full[offset + length - 1]))
                length--;
            chunks.Add(full.Substring(offset, length));
            offset += length;
        }
        return chunks
            .Select(
                (chunk, index) =>
                    $"Question complète · partie {index + 1}/{chunks.Count}\n{chunk}\n{QuestionPartMarker(question.Id, index)}"
            )
            .ToArray();
    }

    public static string FormatFullQuestion(TeamQuestion question)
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
        return builder.ToString();
    }

    private static string Safe(string value) => value.Replace("@", "@​", StringComparison.Ordinal);

    private static string QuestionMarker(Guid id) => $"[rustkins-question:{id:N}]";

    private static string QuestionPartMarker(Guid id, int index) =>
        $"[rustkins-question-part:{id:N}:{index}]";

    private static string AnswerMarker(Guid id) => $"[rustkins-question-answer:{id:N}]";
}
