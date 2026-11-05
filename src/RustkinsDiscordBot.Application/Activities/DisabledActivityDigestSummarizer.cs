using RustkinsDiscordBot.Application.Activities.Contracts;
using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities;

public sealed class DisabledActivityDigestSummarizer : IActivityDigestSummarizer
{
    public bool Enabled => false;

    public Task<ActivityDailySummary> SummarizeAsync(
        ActivityDigest digest,
        CancellationToken cancellationToken
    ) => throw new InvalidOperationException("Activity summary generation is disabled.");
}
