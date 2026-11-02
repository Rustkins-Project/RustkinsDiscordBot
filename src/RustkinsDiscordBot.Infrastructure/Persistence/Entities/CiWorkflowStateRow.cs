namespace RustkinsDiscordBot.Infrastructure.Persistence.Entities;

public sealed class CiWorkflowStateRow
{
    public long RepositoryId { get; set; }
    public long WorkflowId { get; set; }
    public string RefKey { get; set; } = "";
    public int RunNumber { get; set; }
    public int Attempt { get; set; }
    public string? Conclusion { get; set; }
}
