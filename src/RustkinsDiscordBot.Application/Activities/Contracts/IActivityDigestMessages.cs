using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities.Contracts;

public interface IActivityDigestMessages
{
    Task SendAsync(ActivityDigest digest, CancellationToken cancellationToken);
}
