namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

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
    public string State { get; set; } = DurableQueueState.Pending.ToValue();
    public string? LastError { get; set; }
}
