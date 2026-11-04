namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record StoredActivityDigest(
    ActivityDigest Digest,
    bool Published,
    ActivityDailySummary? Summary,
    bool SummaryPublished
);
