using RustkinsDiscordBot.Api.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Infrastructure.ContinuousIntegration;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostWorkflowServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotWorkflows(this IServiceCollection services)
    {
        services.AddScoped<IWorkflowStore, SqliteWorkflowStore>();
        services.AddScoped<WorkflowCoordinator>();
        services.AddScoped<IWorkflowMessages, DiscordWorkflowMessages>();
        services.AddScoped<IWorkflowJobs, GitHubWorkflowJobs>();
        services.AddHostedService<WorkflowWorker>();

        return services;
    }
}
