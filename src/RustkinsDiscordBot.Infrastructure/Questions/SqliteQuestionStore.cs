using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application.Operations;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;
using RustkinsDiscordBot.Application.Questions.Models;
using RustkinsDiscordBot.Domain.Questions;
using RustkinsDiscordBot.Infrastructure.Operations;
using RustkinsDiscordBot.Infrastructure.Persistence;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

namespace RustkinsDiscordBot.Infrastructure.Questions;

public sealed class SqliteQuestionStore(BotDbContext db, TimeProvider? timeProvider = null)
    : IQuestionStore
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<TeamQuestion> CreateOrFindAsync(
        TeamQuestion question,
        CancellationToken cancellationToken
    )
    {
        var existing = await FindByKeyAsync(
            question.RequestedBy,
            question.IdempotencyKey,
            cancellationToken
        );
        if (existing is not null)
            return existing;
        db.AgentQuestions.Add(
            new AgentQuestionRow
            {
                Id = question.Id,
                IdempotencyKey = question.IdempotencyKey,
                RequestedBy = question.RequestedBy,
                RequestHash = question.RequestHash,
                Title = question.Title,
                Question = question.Question,
                Context = question.Context,
                ReferencesJson = JsonSerializer.Serialize(question.References),
                CreatedAt = question.CreatedAt,
                NextPublicationAttemptAt = question.CreatedAt,
            }
        );
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return question;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return await FindByKeyAsync(
                    question.RequestedBy,
                    question.IdempotencyKey,
                    cancellationToken
                ) ?? throw new InvalidOperationException("Question insert failed.");
        }
    }

    public async Task<TeamQuestion?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db
            .AgentQuestions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return row is null ? null : await ToModelAsync(row, cancellationToken);
    }

    public async Task<TeamQuestion?> FindByThreadAsync(
        ulong threadId,
        CancellationToken cancellationToken
    )
    {
        var id = checked((long)threadId);
        var row = await db
            .AgentQuestions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ThreadId == id, cancellationToken);
        return row is null ? null : await ToModelAsync(row, cancellationToken);
    }

    public async Task<IReadOnlyList<TeamQuestion>> GetDuePublicationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var rows = await db
            .AgentQuestions.AsNoTracking()
            .Where(row =>
                row.PublicationState == QuestionPublicationStatus.Pending.ToValue()
                && row.NextPublicationAttemptAt <= now
            )
            .OrderBy(row => row.NextPublicationAttemptAt)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        var result = new List<TeamQuestion>();
        foreach (var row in rows)
            result.Add(await ToModelAsync(row, cancellationToken));
        return result;
    }

    public async Task MarkPublishedAsync(
        Guid id,
        QuestionMessageLocation location,
        CancellationToken cancellationToken
    )
    {
        var row =
            await db.AgentQuestions.FindAsync([id], cancellationToken)
            ?? throw new InvalidOperationException("Question missing.");
        row.GuildId = checked((long)location.GuildId);
        row.ChannelId = checked((long)location.ChannelId);
        row.MessageId = checked((long)location.MessageId);
        row.ThreadId = checked((long)location.ThreadId);
        row.PublicationState = QuestionPublicationStatus.Published.ToValue();
        row.PublicationError = null;
        await DurableQueueCheckpoint.RecordAsync(
            db,
            DurableQueueNames.QuestionPublications,
            _timeProvider.GetUtcNow(),
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailPublicationAsync(
        Guid id,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    )
    {
        var row =
            await db.AgentQuestions.FindAsync([id], cancellationToken)
            ?? throw new InvalidOperationException("Question missing.");
        row.PublicationAttempts++;
        row.PublicationState = (
            !retryable || row.PublicationAttempts >= 5
                ? QuestionPublicationStatus.Failed
                : QuestionPublicationStatus.Pending
        ).ToValue();
        row.NextPublicationAttemptAt =
            row.PublicationState == QuestionPublicationStatus.Pending.ToValue()
                ? RetrySchedule.Next(now, row.PublicationAttempts, retryNotBefore)
                : now;
        row.PublicationError = Truncate(error);
        await db.SaveChangesAsync(cancellationToken);
        return row.PublicationState == QuestionPublicationStatus.Failed.ToValue();
    }

    public async Task<bool> TryAnswerAsync(
        Guid id,
        ValidatedAnswer answer,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var changed = await db
            .AgentQuestions.Where(row =>
                row.Id == id
                && row.Status == QuestionStatus.Pending.ToValue()
                && row.ThreadId != null
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(row => row.Status, QuestionStatus.Answered.ToValue())
                        .SetProperty(
                            row => row.AnswerNoticeState,
                            QuestionAnswerNoticeState.Pending.ToValue()
                        )
                        .SetProperty(row => row.NextAnswerNoticeAttemptAt, answer.ValidatedAt),
                cancellationToken
            );
        if (changed == 0)
            return false;
        db.QuestionAnswers.Add(
            new QuestionAnswerRow
            {
                QuestionId = id,
                MessageId = checked((long)answer.MessageId),
                Content = answer.Content,
                AnsweredByDiscordId = checked((long)answer.AnsweredByDiscordId),
                ValidatedByDiscordId = checked((long)answer.ValidatedByDiscordId),
                ValidatedAt = answer.ValidatedAt,
            }
        );
        db.AuditEvents.Add(
            new AuditEventRow
            {
                Id = Guid.NewGuid(),
                ActorDiscordId = checked((long)answer.ValidatedByDiscordId),
                Action = "question.answer.validate",
                Outcome = "accepted",
                Reference = $"question:{id:N}",
                OccurredAt = answer.ValidatedAt,
            }
        );
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task RecordRejectedValidationAsync(
        AnswerSelection selection,
        CancellationToken cancellationToken
    )
    {
        db.AuditEvents.Add(
            new AuditEventRow
            {
                Id = Guid.NewGuid(),
                ActorDiscordId = checked((long)selection.ValidatedByDiscordId),
                Action = "question.answer.validate",
                Outcome = "rejected",
                Reference = $"thread:{selection.ThreadId}",
                OccurredAt = _timeProvider.GetUtcNow(),
            }
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TeamQuestion>> GetDueAnswerNoticesAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var rows = await db
            .AgentQuestions.AsNoTracking()
            .Where(row =>
                row.AnswerNoticeState == QuestionAnswerNoticeState.Pending.ToValue()
                && row.NextAnswerNoticeAttemptAt <= now
            )
            .OrderBy(row => row.NextAnswerNoticeAttemptAt)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        var result = new List<TeamQuestion>();
        foreach (var row in rows)
            result.Add(await ToModelAsync(row, cancellationToken));
        return result;
    }

    public async Task MarkAnswerNotifiedAsync(
        Guid id,
        QuestionMessageLocation location,
        CancellationToken cancellationToken
    )
    {
        var row =
            await db.AgentQuestions.FindAsync([id], cancellationToken)
            ?? throw new InvalidOperationException("Question missing.");
        row.AnswerNoticeState = QuestionAnswerNoticeState.Completed.ToValue();
        row.AnswerNoticeError = null;
        row.GuildId = checked((long)location.GuildId);
        row.ChannelId = checked((long)location.ChannelId);
        row.MessageId = checked((long)location.MessageId);
        row.ThreadId = checked((long)location.ThreadId);
        await DurableQueueCheckpoint.RecordAsync(
            db,
            DurableQueueNames.QuestionAnswerNotices,
            _timeProvider.GetUtcNow(),
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailAnswerNoticeAsync(
        Guid id,
        DateTimeOffset now,
        string error,
        CancellationToken cancellationToken,
        bool retryable = true,
        DateTimeOffset? retryNotBefore = null
    )
    {
        var row =
            await db.AgentQuestions.FindAsync([id], cancellationToken)
            ?? throw new InvalidOperationException("Question missing.");
        row.AnswerNoticeAttempts++;
        row.AnswerNoticeState = (
            !retryable || row.AnswerNoticeAttempts >= 5
                ? QuestionAnswerNoticeState.Failed
                : QuestionAnswerNoticeState.Pending
        ).ToValue();
        row.NextAnswerNoticeAttemptAt =
            row.AnswerNoticeState == QuestionAnswerNoticeState.Pending.ToValue()
                ? RetrySchedule.Next(now, row.AnswerNoticeAttempts, retryNotBefore)
                : now;
        row.AnswerNoticeError = Truncate(error);
        await db.SaveChangesAsync(cancellationToken);
        return row.AnswerNoticeState == QuestionAnswerNoticeState.Failed.ToValue();
    }

    private async Task<TeamQuestion?> FindByKeyAsync(
        string actor,
        Guid key,
        CancellationToken cancellationToken
    )
    {
        var row = await db
            .AgentQuestions.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.RequestedBy == actor && item.IdempotencyKey == key,
                cancellationToken
            );
        return row is null ? null : await ToModelAsync(row, cancellationToken);
    }

    private async Task<TeamQuestion> ToModelAsync(
        AgentQuestionRow row,
        CancellationToken cancellationToken
    )
    {
        var answer = await db
            .QuestionAnswers.AsNoTracking()
            .SingleOrDefaultAsync(item => item.QuestionId == row.Id, cancellationToken);
        return new TeamQuestion(
            row.Id,
            row.IdempotencyKey,
            row.RequestedBy,
            row.RequestHash,
            row.Title,
            row.Question,
            row.Context,
            JsonSerializer.Deserialize<QuestionReference[]>(row.ReferencesJson) ?? [],
            QuestionStatusValues.Parse(row.Status),
            row.CreatedAt,
            row.GuildId is long guild ? checked((ulong)guild) : null,
            row.ChannelId is long channel ? checked((ulong)channel) : null,
            row.MessageId is long message ? checked((ulong)message) : null,
            row.ThreadId is long thread ? checked((ulong)thread) : null,
            answer is null
                ? null
                : new ValidatedAnswer(
                    checked((ulong)answer.MessageId),
                    answer.Content,
                    checked((ulong)answer.AnsweredByDiscordId),
                    checked((ulong)answer.ValidatedByDiscordId),
                    answer.ValidatedAt
                ),
            QuestionPublicationStatusValues.Parse(row.PublicationState)
        );
    }

    private static string Truncate(string error) => error[..Math.Min(error.Length, 500)];
}
