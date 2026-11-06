using System.Text.Json;
using RustkinsDiscordBot.Application.Activities.Models;
using RustkinsDiscordBot.Domain.ContinuousIntegration;
using RustkinsDiscordBot.Domain.PullRequests;

namespace RustkinsDiscordBot.UnitTests;

public sealed class BusinessStateTests
{
    [Fact]
    public void PersistedValues_RoundTripThroughExplicitConversions()
    {
        Assert.All(
            Enum.GetValues<PullRequestState>(),
            state => Assert.Equal(state, PullRequestStateValues.Parse(state.ToValue()))
        );
        Assert.All(
            Enum.GetValues<WorkflowConclusion>(),
            conclusion =>
                Assert.Equal(conclusion, WorkflowConclusionValues.Parse(conclusion.ToValue()))
        );
        Assert.All(
            Enum.GetValues<ActivityType>(),
            type => Assert.Equal(type, ActivityTypeValues.Parse(type.ToValue()))
        );
        Assert.All(
            Enum.GetValues<ActivityStatus>(),
            status => Assert.Equal(status, ActivityStatusValues.Parse(status.ToValue()))
        );
    }

    [Fact]
    public void UnknownValues_AreRejectedAtBoundaries()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PullRequestStateValues.Parse("unknown"));
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkflowConclusionValues.Parse("unknown"));
        Assert.False(WorkflowConclusionValues.TryParse("unknown", out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => ActivityTypeValues.Parse("unknown"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ActivityStatusValues.Parse("unknown"));
    }

    [Fact]
    public void ActivityJson_PreservesExistingStringValues()
    {
        var activity = new ProjectActivity(
            "typed-state",
            "Alexis",
            "Type activity state",
            ActivityType.QuickTask,
            ActivityStatus.InProgress,
            new DateTimeOffset(2026, 11, 6, 8, 0, 0, TimeSpan.Zero)
        );

        var json = JsonSerializer.Serialize(activity);
        var restored = JsonSerializer.Deserialize<ProjectActivity>(json);

        Assert.Contains("\"Type\":\"quick_task\"", json);
        Assert.Contains("\"Status\":\"in_progress\"", json);
        Assert.Equal(ActivityType.QuickTask, restored?.Type);
        Assert.Equal(ActivityStatus.InProgress, restored?.Status);
    }
}
