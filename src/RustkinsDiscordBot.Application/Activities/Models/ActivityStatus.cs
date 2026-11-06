using System.Text.Json.Serialization;

namespace RustkinsDiscordBot.Application.Activities.Models;

[JsonConverter(typeof(JsonStringEnumConverter<ActivityStatus>))]
public enum ActivityStatus
{
    [JsonStringEnumMemberName("in_progress")]
    InProgress,

    [JsonStringEnumMemberName("blocked")]
    Blocked,

    [JsonStringEnumMemberName("paused")]
    Paused,

    [JsonStringEnumMemberName("completed")]
    Completed,

    [JsonStringEnumMemberName("abandoned")]
    Abandoned,
}

public static class ActivityStatusValues
{
    public static string ToValue(this ActivityStatus status) =>
        status switch
        {
            ActivityStatus.InProgress => "in_progress",
            ActivityStatus.Blocked => "blocked",
            ActivityStatus.Paused => "paused",
            ActivityStatus.Completed => "completed",
            ActivityStatus.Abandoned => "abandoned",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static ActivityStatus Parse(string value) =>
        value switch
        {
            "in_progress" => ActivityStatus.InProgress,
            "blocked" => ActivityStatus.Blocked,
            "paused" => ActivityStatus.Paused,
            "completed" => ActivityStatus.Completed,
            "abandoned" => ActivityStatus.Abandoned,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown activity status."
            ),
        };
}
