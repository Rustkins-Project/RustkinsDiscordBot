using RustkinsDiscordBot.Api.Activities;
using RustkinsDiscordBot.Api.Extensions;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Application.Extensions;
using RustkinsDiscordBot.Infrastructure.Extensions;

if (args.Contains("--health-check", StringComparer.Ordinal))
{
    Environment.ExitCode = await ContainerHealthCheck.RunAsync();
    return;
}

if (args.Contains("--provision-ollama-model", StringComparer.Ordinal))
{
    Environment.ExitCode = await OllamaModelProvisioner.RunAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.ConfigureRustkinsBotHost();
builder.Services.AddRustkinsBotServices();

var app = builder.Build();

if (args.Contains("--migrate", StringComparer.Ordinal))
{
    await app.Services.MigrateRustkinsBotDatabaseAsync();
    return;
}

app.Services.ValidateRustkinsBotApplication();
app.ConfigureRustkinsBotPipeline();

await app.RunAsync();

public partial class Program;
