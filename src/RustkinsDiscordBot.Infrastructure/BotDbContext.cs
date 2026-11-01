using Microsoft.EntityFrameworkCore;

namespace RustkinsDiscordBot.Infrastructure;

public sealed class BotDbContext(DbContextOptions<BotDbContext> options) : DbContext(options)
{
    public DbSet<TrackedPrRow> TrackedPullRequests => Set<TrackedPrRow>();
    public DbSet<GitHubDeliveryRow> GitHubDeliveries => Set<GitHubDeliveryRow>();
    public DbSet<PrReminderRow> PullRequestReminders => Set<PrReminderRow>();
    public DbSet<AgentQuestionRow> AgentQuestions => Set<AgentQuestionRow>();
    public DbSet<QuestionAnswerRow> QuestionAnswers => Set<QuestionAnswerRow>();
    public DbSet<CiWorkflowStateRow> CiWorkflowStates => Set<CiWorkflowStateRow>();
    public DbSet<CiWorkflowDeliveryRow> CiWorkflowDeliveries => Set<CiWorkflowDeliveryRow>();
    public DbSet<CiNotificationRow> CiNotifications => Set<CiNotificationRow>();
    public DbSet<MonitoredRunnerRow> MonitoredRunners => Set<MonitoredRunnerRow>();
    public DbSet<QueuedJobRow> QueuedJobs => Set<QueuedJobRow>();
    public DbSet<InfrastructureNotificationRow> InfrastructureNotifications =>
        Set<InfrastructureNotificationRow>();
    public DbSet<AuditEventRow> AuditEvents => Set<AuditEventRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TrackedPrRow>().HasKey(row => new { row.RepositoryId, row.Number });
        modelBuilder.Entity<GitHubDeliveryRow>().HasKey(row => row.Id);
        modelBuilder
            .Entity<PrReminderRow>()
            .HasKey(row => new
            {
                row.RepositoryId,
                row.Number,
                row.Ordinal,
            });
        modelBuilder.Entity<AgentQuestionRow>().HasKey(row => row.Id);
        modelBuilder
            .Entity<AgentQuestionRow>()
            .HasIndex(row => new { row.RequestedBy, row.IdempotencyKey })
            .IsUnique();
        modelBuilder.Entity<AgentQuestionRow>().HasIndex(row => row.ThreadId).IsUnique();
        modelBuilder.Entity<QuestionAnswerRow>().HasKey(row => row.QuestionId);
        modelBuilder
            .Entity<QuestionAnswerRow>()
            .HasOne<AgentQuestionRow>()
            .WithOne()
            .HasForeignKey<QuestionAnswerRow>(row => row.QuestionId);
        modelBuilder
            .Entity<CiWorkflowStateRow>()
            .HasKey(row => new
            {
                row.RepositoryId,
                row.WorkflowId,
                row.RefKey,
            });
        modelBuilder.Entity<CiWorkflowDeliveryRow>().HasKey(row => row.Id);
        modelBuilder.Entity<CiNotificationRow>().HasKey(row => row.Id);
        modelBuilder
            .Entity<CiNotificationRow>()
            .HasIndex(row => new
            {
                row.RunId,
                row.Attempt,
                row.Kind,
            })
            .IsUnique();
        modelBuilder
            .Entity<MonitoredRunnerRow>()
            .HasKey(row => new { row.Organization, row.RunnerId });
        modelBuilder.Entity<QueuedJobRow>().HasKey(row => new { row.Repository, row.JobId });
        modelBuilder.Entity<InfrastructureNotificationRow>().HasKey(row => row.Id);
        modelBuilder.Entity<AuditEventRow>().HasKey(row => row.Id);
        modelBuilder
            .Entity<InfrastructureNotificationRow>()
            .HasIndex(row => new
            {
                row.Subject,
                row.Episode,
                row.Kind,
            })
            .IsUnique();
    }
}

public sealed class MonitoredRunnerRow
{
    public string Organization { get; set; } = "";
    public long RunnerId { get; set; }
    public string Name { get; set; } = "";
    public bool Offline { get; set; }
    public int ConsecutiveOffline { get; set; }
    public int Episode { get; set; }
}

public sealed class QueuedJobRow
{
    public string Repository { get; set; } = "";
    public long JobId { get; set; }
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public bool Active { get; set; }
    public int Episode { get; set; }
}

public sealed class InfrastructureNotificationRow
{
    public Guid Id { get; set; }
    public string Subject { get; set; } = "";
    public int Episode { get; set; }
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = "pending";
    public string? LastError { get; set; }
}

public sealed class TrackedPrRow
{
    public long RepositoryId { get; set; }
    public string Repository { get; set; } = "";
    public int Number { get; set; }
    public long? DiscordChannelId { get; set; }
    public long? DiscordMessageId { get; set; }
    public string State { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset? LastRemindedAt { get; set; }
    public int ReminderCount { get; set; }
}

public sealed class AuditEventRow
{
    public Guid Id { get; set; }
    public long ActorDiscordId { get; set; }
    public string Action { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class GitHubDeliveryRow
{
    public Guid Id { get; set; }
    public string EventName { get; set; } = "";
    public long RepositoryId { get; set; }
    public string Repository { get; set; } = "";
    public int Number { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = "pending";
    public string? LastError { get; set; }
}

public sealed class PrReminderRow
{
    public long RepositoryId { get; set; }
    public int Number { get; set; }
    public int Ordinal { get; set; }
    public DateTimeOffset ReservedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = "pending";
}

public sealed class AgentQuestionRow
{
    public Guid Id { get; set; }
    public Guid IdempotencyKey { get; set; }
    public string RequestedBy { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string Title { get; set; } = "";
    public string Question { get; set; } = "";
    public string Context { get; set; } = "";
    public string ReferencesJson { get; set; } = "[]";
    public string Status { get; set; } = "pending";
    public DateTimeOffset CreatedAt { get; set; }
    public long? GuildId { get; set; }
    public long? ChannelId { get; set; }
    public long? MessageId { get; set; }
    public long? ThreadId { get; set; }
    public string PublicationState { get; set; } = "pending";
    public int PublicationAttempts { get; set; }
    public DateTimeOffset NextPublicationAttemptAt { get; set; }
    public string? PublicationError { get; set; }
    public string AnswerNoticeState { get; set; } = "none";
    public int AnswerNoticeAttempts { get; set; }
    public DateTimeOffset NextAnswerNoticeAttemptAt { get; set; }
    public string? AnswerNoticeError { get; set; }
}

public sealed class QuestionAnswerRow
{
    public Guid QuestionId { get; set; }
    public long MessageId { get; set; }
    public string Content { get; set; } = "";
    public long AnsweredByDiscordId { get; set; }
    public long ValidatedByDiscordId { get; set; }
    public DateTimeOffset ValidatedAt { get; set; }
}

public sealed class CiWorkflowStateRow
{
    public long RepositoryId { get; set; }
    public long WorkflowId { get; set; }
    public string RefKey { get; set; } = "";
    public int RunNumber { get; set; }
    public int Attempt { get; set; }
    public string? Conclusion { get; set; }
}

public sealed class CiWorkflowDeliveryRow
{
    public Guid Id { get; set; }
    public long RepositoryId { get; set; }
    public string Repository { get; set; } = "";
    public long WorkflowId { get; set; }
    public string WorkflowName { get; set; } = "";
    public string RefKey { get; set; } = "";
    public string RefLabel { get; set; } = "";
    public long RunId { get; set; }
    public int RunNumber { get; set; }
    public int Attempt { get; set; }
    public string Conclusion { get; set; } = "";
    public string HeadSha { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = "pending";
    public string? LastError { get; set; }
}

public sealed class CiNotificationRow
{
    public Guid Id { get; set; }
    public long RepositoryId { get; set; }
    public string Repository { get; set; } = "";
    public long WorkflowId { get; set; }
    public string WorkflowName { get; set; } = "";
    public string RefKey { get; set; } = "";
    public string RefLabel { get; set; } = "";
    public long RunId { get; set; }
    public int RunNumber { get; set; }
    public int Attempt { get; set; }
    public string Conclusion { get; set; } = "";
    public string HeadSha { get; set; } = "";
    public string Url { get; set; } = "";
    public string Kind { get; set; } = "";
    public string FailedJobsJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = "pending";
    public string? LastError { get; set; }
}
