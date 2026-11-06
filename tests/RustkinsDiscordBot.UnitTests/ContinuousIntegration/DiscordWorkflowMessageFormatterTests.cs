using RustkinsDiscordBot.Api.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Models;
using RustkinsDiscordBot.Domain.ContinuousIntegration;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordWorkflowMessageFormatterTests
{
    [Fact]
    public void DiscordMessage_ContainsJobNamesAndLinkWithinLimit()
    {
        var notification = new WorkflowNotification(
            Guid.NewGuid(),
            Run(2, 1, "failure"),
            WorkflowNotificationKind.Failure,
            Enumerable
                .Range(0, 40)
                .Select(index => $"failed-job-{index}-" + new string('x', 100))
                .ToArray()
        );
        var content = DiscordWorkflowMessages.Format(notification);
        Assert.Contains("failed-job-0", content);
        Assert.Contains("https://github.com/Rustkins/bot/actions/runs/102", content);
        Assert.Contains("jobs (voir GitHub)", content);
        Assert.True(content.Length <= 2000);
        Assert.EndsWith($"[rustkins-ci:{notification.Id:N}]", content);
    }

    private static WorkflowRun Run(int number, int attempt, string conclusion) =>
        new(
            42,
            "Rustkins/bot",
            9,
            "CI",
            "branch:main",
            "main",
            100 + number,
            number,
            attempt,
            WorkflowConclusionValues.Parse(conclusion),
            "abcdef123456",
            $"https://github.com/Rustkins/bot/actions/runs/{100 + number}"
        );
}
