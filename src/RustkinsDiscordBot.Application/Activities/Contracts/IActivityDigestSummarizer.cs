using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities.Contracts;

public interface IActivityDigestSummarizer
{
    bool Enabled { get; }

    Task<ActivityDailySummary> SummarizeAsync(
        ActivityDigest digest,
        CancellationToken cancellationToken
    );
}
