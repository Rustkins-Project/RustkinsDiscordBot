using RustkinsDiscordBot.Api.ContinuousIntegration;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostWorkflowServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotWorkflows(this IServiceCollection services)
    {
        services.AddScoped<IWorkflowMessages, DiscordWorkflowMessages>();
        services.AddHostedService<WorkflowWorker>();

        return services;
    }
}
