using System.Text.Json.Serialization;

namespace RustkinsDiscordBot.Application.Activities.Models;

[JsonConverter(typeof(JsonStringEnumConverter<ActivityType>))]
public enum ActivityType
{
    [JsonStringEnumMemberName("quick_task")]
    QuickTask,

    [JsonStringEnumMemberName("feature")]
    Feature,

    [JsonStringEnumMemberName("bugfix")]
    Bugfix,

    [JsonStringEnumMemberName("maintenance")]
    Maintenance,

    [JsonStringEnumMemberName("documentation")]
    Documentation,

    [JsonStringEnumMemberName("research")]
    Research,

    [JsonStringEnumMemberName("other")]
    Other,
}

public static class ActivityTypeValues
{
    public static string ToValue(this ActivityType type) =>
        type switch
        {
            ActivityType.QuickTask => "quick_task",
            ActivityType.Feature => "feature",
            ActivityType.Bugfix => "bugfix",
            ActivityType.Maintenance => "maintenance",
            ActivityType.Documentation => "documentation",
            ActivityType.Research => "research",
            ActivityType.Other => "other",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };

    public static ActivityType Parse(string value) =>
        value switch
        {
            "quick_task" => ActivityType.QuickTask,
            "feature" => ActivityType.Feature,
            "bugfix" => ActivityType.Bugfix,
            "maintenance" => ActivityType.Maintenance,
            "documentation" => ActivityType.Documentation,
            "research" => ActivityType.Research,
            "other" => ActivityType.Other,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown activity type."
            ),
        };
}
