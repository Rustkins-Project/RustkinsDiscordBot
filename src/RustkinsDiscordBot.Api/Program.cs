using RustkinsDiscordBot.Api.Extensions;
using RustkinsDiscordBot.Application.Extensions;
using RustkinsDiscordBot.Infrastructure.Extensions;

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
