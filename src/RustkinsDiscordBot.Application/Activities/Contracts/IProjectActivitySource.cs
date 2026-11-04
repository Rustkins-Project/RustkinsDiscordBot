using RustkinsDiscordBot.Application.Activities.Models;

namespace RustkinsDiscordBot.Application.Activities.Contracts;

public interface IProjectActivitySource
{
    Task<IReadOnlyList<ProjectActivity>> GetAsync(CancellationToken cancellationToken);
}
