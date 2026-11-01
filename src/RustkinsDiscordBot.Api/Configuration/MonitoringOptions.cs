namespace RustkinsDiscordBot.Api.Configuration;

public sealed class MonitoringOptions
{
    public const string SectionName = "Monitoring";
    public int RunnerPollMinutes { get; set; } = 5;
    public int RunnerOfflineConsecutiveChecks { get; set; } = 2;
    public int QueuedJobThresholdMinutes { get; set; } = 20;
    public bool NotifyQueuedJobResolution { get; set; }
    public List<MonitoredRunnerOptions> Runners { get; set; } = [];
}

public sealed class MonitoredRunnerOptions
{
    public string Organization { get; set; } = "";
    public long Id { get; set; }
}
