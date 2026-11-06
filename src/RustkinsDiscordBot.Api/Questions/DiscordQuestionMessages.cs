using System.Text;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Discord;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Api.Questions;

public sealed class DiscordQuestionMessages(
    IDiscordRestClient client,
    DiscordMessageReconciler reconciler,
    IOptions<DiscordOptions> options
) : IQuestionMessages
{
    public async Task<QuestionMessageLocation> PublishAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    )
    {
        var channelId = options.Value.Channels.AgentQuestions;
        var marker = QuestionMarker(question.Id);
        var existingMessage = await reconciler.FindAsync(
            channelId,
            marker,
            question.CreatedAt,
            cancellationToken
        );
        ulong? messageId = existingMessage?.Id;
        if (messageId is null)
        {
            messageId = await client.SendMessageAsync(
                channelId,
                Format(question),
                [],
                cancellationToken
            );
        }

        DiscordGuildThread thread;
        try
        {
            thread = await client.CreateGuildThreadAsync(
                channelId,
                messageId.Value,
                question.Title[..Math.Min(question.Title.Length, 90)],
                cancellationToken
            );
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            var recovered = await client.GetGuildThreadAsync(messageId.Value, cancellationToken);
            if (recovered?.ParentId != channelId)
                throw;
            thread = recovered;
        }
        await PublishFullQuestionAsync(question, thread.Id, cancellationToken);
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
        CancellationToken cancellationToken
    )
    {
        var parts = FormatThreadParts(question);
        if (parts.Count == 0)
            return;
        for (var index = 0; index < parts.Count; index++)
        {
            var marker = QuestionPartMarker(question.Id, index);
            if (
                await reconciler.FindAsync(threadId, marker, question.CreatedAt, cancellationToken)
                is not null
            )
                continue;
            await client.SendMessageAsync(threadId, parts[index], [], cancellationToken);
        }
    }

    public async Task<QuestionMessageLocation> NotifyAnsweredAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    )
    {
        if (
            question.GuildId is not ulong guildId
            || question.ChannelId is not ulong channelId
            || question.MessageId is not ulong messageId
            || question.ThreadId is not ulong threadId
            || question.Answer is null
        )
            throw new InvalidOperationException("Answered question has no Discord location.");
        var current = new QuestionMessageLocation(guildId, channelId, messageId, threadId);
        return await DiscordReferenceRepair.RecoverAsync(
            () => UpdateAnsweredAsync(question, current, cancellationToken),
            async () =>
            {
                var repaired = await PublishAsync(question, cancellationToken);
                await EnsureAnswerNoticeAsync(question, repaired.ThreadId, cancellationToken);
                return repaired;
            }
        );
    }

    private async Task<QuestionMessageLocation> UpdateAnsweredAsync(
        TeamQuestion question,
        QuestionMessageLocation location,
        CancellationToken cancellationToken
    )
    {
        await client.ModifyMessageAsync(
            location.ChannelId,
            location.MessageId,
            Format(question),
            [],
            cancellationToken
        );
        await EnsureAnswerNoticeAsync(question, location.ThreadId, cancellationToken);
        return location;
    }

    private async Task EnsureAnswerNoticeAsync(
        TeamQuestion question,
        ulong threadId,
        CancellationToken cancellationToken
    )
    {
        if (question.Answer is null)
            throw new InvalidOperationException("Answered question has no answer.");
        var marker = AnswerMarker(question.Id);
        if (
            await reconciler.FindAsync(
                threadId,
                marker,
                question.Answer.ValidatedAt,
                cancellationToken
            )
            is not null
        )
            return;
        await client.SendMessageAsync(
            threadId,
            $"Réponse validée par <@{question.Answer.ValidatedByDiscordId}>. {marker}",
            [],
            cancellationToken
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
            $"Demandée par {Safe(question.RequestedBy)} · Statut : {question.Status.ToValue()}"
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
