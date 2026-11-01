using Microsoft.EntityFrameworkCore;

namespace RustkinsDiscordBot;

public sealed class BotDbContext(DbContextOptions<BotDbContext> options) : DbContext(options)
{
    public DbSet<TrackedPr> TrackedPrs => Set<TrackedPr>();
    public DbSet<AgentQuestion> AgentQuestions => Set<AgentQuestion>();
    public DbSet<QuestionAnswer> QuestionAnswers => Set<QuestionAnswer>();
    public DbSet<GitHubDelivery> GitHubDeliveries => Set<GitHubDelivery>();
    public DbSet<PendingOperation> PendingOperations => Set<PendingOperation>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<TrackedPr>().HasIndex(pr => new { pr.RepositoryId, pr.Number }).IsUnique();
        model
            .Entity<AgentQuestion>()
            .HasIndex(q => new { q.RequestedBy, q.IdempotencyKey })
            .IsUnique();
        model.Entity<QuestionAnswer>().HasIndex(a => a.QuestionId).IsUnique();
        model.Entity<GitHubDelivery>().HasIndex(d => d.DeliveryId).IsUnique();
        model.Entity<PendingOperation>().HasIndex(o => o.NextAttemptAt);
    }
}

public sealed class TrackedPr
{
    public Guid Id { get; set; }
    public long RepositoryId { get; set; }
    public int Number { get; set; }
    public string DiscordChannelId { get; set; } = "";
    public string DiscordMessageId { get; set; } = "";
    public string GitHubState { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? LastRemindedAt { get; set; }
    public int ReminderCount { get; set; }
}

public sealed class AgentQuestion
{
    public Guid Id { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public string Title { get; set; } = "";
    public string Question { get; set; } = "";
    public string Context { get; set; } = "";
    public string ReferencesJson { get; set; } = "[]";
    public string Status { get; set; } = "publication_pending";
    public string? DiscordThreadId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class QuestionAnswer
{
    public Guid Id { get; set; }
    public Guid QuestionId { get; set; }
    public string DiscordMessageId { get; set; } = "";
    public string Content { get; set; } = "";
    public string AnsweredByDiscordId { get; set; } = "";
    public string ValidatedByDiscordId { get; set; } = "";
    public DateTimeOffset ValidatedAt { get; set; }
}

public sealed class GitHubDelivery
{
    public Guid Id { get; set; }
    public string DeliveryId { get; set; } = "";
    public string EventType { get; set; } = "";
    public string Status { get; set; } = "pending";
    public DateTimeOffset ReceivedAt { get; set; }
}

public sealed class PendingOperation
{
    public Guid Id { get; set; }
    public string Type { get; set; } = "";
    public string SubjectId { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public string Status { get; set; } = "pending";
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class AuditEvent
{
    public Guid Id { get; set; }
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Result { get; set; } = "";
    public string SubjectId { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
}
