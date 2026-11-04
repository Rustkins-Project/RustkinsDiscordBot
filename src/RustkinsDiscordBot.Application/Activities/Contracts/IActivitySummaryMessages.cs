using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities.Contracts;

public interface IActivitySummaryMessages
{
    Task SendAsync(
        ActivityDigest digest,
        ActivityDailySummary summary,
        CancellationToken cancellationToken
    );
}
