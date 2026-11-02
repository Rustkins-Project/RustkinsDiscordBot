using RustkinsDiscordBot.Api.Extensions;

var builder = WebApplication.CreateBuilder(args);
builder.ConfigureRustkinsBotHost();
builder.Services.AddRustkinsBotServices(builder.Configuration);

var app = builder.Build();

if (args.Contains("--migrate", StringComparer.Ordinal))
{
    await app.MigrateRustkinsBotDatabaseAsync();
    return;
}

app.ConfigureRustkinsBotPipeline();

await app.RunAsync();

public partial class Program;
