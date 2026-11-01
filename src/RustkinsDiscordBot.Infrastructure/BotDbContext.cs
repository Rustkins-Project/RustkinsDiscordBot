using Microsoft.EntityFrameworkCore;

namespace RustkinsDiscordBot.Infrastructure;

public sealed class BotDbContext(DbContextOptions<BotDbContext> options) : DbContext(options)
{
    public DbSet<TrackedPrRow> TrackedPullRequests => Set<TrackedPrRow>();
    public DbSet<GitHubDeliveryRow> GitHubDeliveries => Set<GitHubDeliveryRow>();
    public DbSet<PrReminderRow> PullRequestReminders => Set<PrReminderRow>();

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
    }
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
    public DateTimeOffset? LastRemindedAt { get; set; }
    public int ReminderCount { get; set; }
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
