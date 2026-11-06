namespace RustkinsDiscordBot.Domain.ContinuousIntegration;

public enum WorkflowConclusion
{
    Failure,
    Success,
    Cancelled,
}

public static class WorkflowConclusionValues
{
    public static string ToValue(this WorkflowConclusion conclusion) =>
        conclusion switch
        {
            WorkflowConclusion.Failure => "failure",
            WorkflowConclusion.Success => "success",
            WorkflowConclusion.Cancelled => "cancelled",
            _ => throw new ArgumentOutOfRangeException(nameof(conclusion), conclusion, null),
        };

    public static WorkflowConclusion Parse(string value) =>
        TryParse(value, out var conclusion)
            ? conclusion
            : throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown workflow conclusion."
            );

    public static bool TryParse(string? value, out WorkflowConclusion conclusion)
    {
        conclusion = value switch
        {
            "failure" => WorkflowConclusion.Failure,
            "success" => WorkflowConclusion.Success,
            "cancelled" => WorkflowConclusion.Cancelled,
            _ => default,
        };
        return value is "failure" or "success" or "cancelled";
    }
}
