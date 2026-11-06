using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Infrastructure.Persistence.Entities;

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
    public DbSet<DurableQueueCheckpointRow> DurableQueueCheckpoints =>
        Set<DurableQueueCheckpointRow>();
    public DbSet<ActivityDigestRow> ActivityDigests => Set<ActivityDigestRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TrackedPrRow>().HasKey(row => new { row.RepositoryId, row.Number });
        ConfigureNullableDeadline(modelBuilder.Entity<TrackedPrRow>(), row => row.ClosedAt);
        modelBuilder.Entity<TrackedPrRow>().HasIndex(row => new { row.State, row.ClosedAt });
        modelBuilder.Entity<GitHubDeliveryRow>().HasKey(row => row.Id);
        ConfigureDeadline(modelBuilder.Entity<GitHubDeliveryRow>(), row => row.ReceivedAt);
        ConfigureDeadline(modelBuilder.Entity<GitHubDeliveryRow>(), row => row.NextAttemptAt);
        modelBuilder
            .Entity<GitHubDeliveryRow>()
            .HasIndex(row => new { row.State, row.NextAttemptAt });
        modelBuilder.Entity<GitHubDeliveryRow>().HasIndex(row => row.ReceivedAt);
        modelBuilder
            .Entity<PrReminderRow>()
            .HasKey(row => new
            {
                row.RepositoryId,
                row.Number,
                row.Ordinal,
            });
        ConfigureDeadline(modelBuilder.Entity<PrReminderRow>(), row => row.NextAttemptAt);
        modelBuilder.Entity<PrReminderRow>().HasIndex(row => new { row.State, row.NextAttemptAt });
        modelBuilder.Entity<AgentQuestionRow>().HasKey(row => row.Id);
        ConfigureDeadline(modelBuilder.Entity<AgentQuestionRow>(), row => row.CreatedAt);
        modelBuilder
            .Entity<AgentQuestionRow>()
            .HasIndex(row => new { row.RequestedBy, row.IdempotencyKey })
            .IsUnique();
        modelBuilder.Entity<AgentQuestionRow>().HasIndex(row => row.ThreadId).IsUnique();
        ConfigureDeadline(
            modelBuilder.Entity<AgentQuestionRow>(),
            row => row.NextPublicationAttemptAt
        );
        modelBuilder
            .Entity<AgentQuestionRow>()
            .HasIndex(row => new { row.PublicationState, row.NextPublicationAttemptAt });
        ConfigureDeadline(
            modelBuilder.Entity<AgentQuestionRow>(),
            row => row.NextAnswerNoticeAttemptAt
        );
        modelBuilder
            .Entity<AgentQuestionRow>()
            .HasIndex(row => new { row.AnswerNoticeState, row.NextAnswerNoticeAttemptAt });
        modelBuilder
            .Entity<AgentQuestionRow>()
            .HasIndex(row => new
            {
                row.PublicationState,
                row.AnswerNoticeState,
                row.CreatedAt,
            });
        modelBuilder.Entity<QuestionAnswerRow>().HasKey(row => row.QuestionId);
        ConfigureDeadline(modelBuilder.Entity<QuestionAnswerRow>(), row => row.ValidatedAt);
        modelBuilder.Entity<QuestionAnswerRow>().HasIndex(row => row.ValidatedAt);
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
        ConfigureDeadline(modelBuilder.Entity<CiWorkflowDeliveryRow>(), row => row.ReceivedAt);
        ConfigureDeadline(modelBuilder.Entity<CiWorkflowDeliveryRow>(), row => row.NextAttemptAt);
        modelBuilder
            .Entity<CiWorkflowDeliveryRow>()
            .HasIndex(row => new { row.State, row.NextAttemptAt });
        modelBuilder.Entity<CiWorkflowDeliveryRow>().HasIndex(row => row.ReceivedAt);
        modelBuilder.Entity<CiNotificationRow>().HasKey(row => row.Id);
        ConfigureDeadline(modelBuilder.Entity<CiNotificationRow>(), row => row.CreatedAt);
        ConfigureDeadline(modelBuilder.Entity<CiNotificationRow>(), row => row.NextAttemptAt);
        modelBuilder
            .Entity<CiNotificationRow>()
            .HasIndex(row => new { row.State, row.NextAttemptAt });
        modelBuilder.Entity<CiNotificationRow>().HasIndex(row => new { row.State, row.CreatedAt });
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
        ConfigureDeadline(
            modelBuilder.Entity<InfrastructureNotificationRow>(),
            row => row.CreatedAt
        );
        ConfigureDeadline(
            modelBuilder.Entity<InfrastructureNotificationRow>(),
            row => row.NextAttemptAt
        );
        modelBuilder
            .Entity<InfrastructureNotificationRow>()
            .HasIndex(row => new { row.State, row.NextAttemptAt });
        modelBuilder
            .Entity<InfrastructureNotificationRow>()
            .HasIndex(row => new { row.State, row.CreatedAt });
        modelBuilder.Entity<AuditEventRow>().HasKey(row => row.Id);
        ConfigureDeadline(modelBuilder.Entity<AuditEventRow>(), row => row.OccurredAt);
        modelBuilder.Entity<AuditEventRow>().HasIndex(row => row.OccurredAt);
        modelBuilder.Entity<DurableQueueCheckpointRow>().HasKey(row => row.Name);
        modelBuilder.Entity<ActivityDigestRow>().HasKey(row => row.ReportDate);
        ConfigureNullableDeadline(
            modelBuilder.Entity<ActivityDigestRow>(),
            row => row.PublicationLastAttemptedAt
        );
        ConfigureNullableDeadline(
            modelBuilder.Entity<ActivityDigestRow>(),
            row => row.PublicationNextAttemptAt
        );
        ConfigureNullableDeadline(
            modelBuilder.Entity<ActivityDigestRow>(),
            row => row.SummaryLastAttemptedAt
        );
        ConfigureNullableDeadline(
            modelBuilder.Entity<ActivityDigestRow>(),
            row => row.SummaryNextAttemptAt
        );
        modelBuilder
            .Entity<ActivityDigestRow>()
            .HasIndex(row => new { row.PublicationState, row.PublicationNextAttemptAt });
        modelBuilder
            .Entity<ActivityDigestRow>()
            .HasIndex(row => new { row.SummaryState, row.SummaryNextAttemptAt });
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

    private static void ConfigureDeadline<TEntity>(
        Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> entity,
        System.Linq.Expressions.Expression<Func<TEntity, DateTimeOffset>> deadline
    )
        where TEntity : class
    {
        entity
            .Property(deadline)
            .HasConversion(
                value => value.ToUnixTimeMilliseconds(),
                value => DateTimeOffset.FromUnixTimeMilliseconds(value)
            );
    }

    private static void ConfigureNullableDeadline<TEntity>(
        Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> entity,
        System.Linq.Expressions.Expression<Func<TEntity, DateTimeOffset?>> deadline
    )
        where TEntity : class
    {
        entity
            .Property(deadline)
            .HasConversion(
                value => value.HasValue ? value.Value.ToUnixTimeMilliseconds() : (long?)null,
                value =>
                    value.HasValue
                        ? DateTimeOffset.FromUnixTimeMilliseconds(value.Value)
                        : (DateTimeOffset?)null
            );
    }
}
