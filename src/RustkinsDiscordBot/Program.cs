using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NetCord.Gateway;
using NetCord.Hosting.Gateway;
using RustkinsDiscordBot;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.Services.AddDbContext<BotDbContext>(
    (services, options) =>
    {
        var connectionString = services
            .GetRequiredService<IConfiguration>()
            .GetConnectionString("BotDb");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:BotDb is required.");
        options.UseSqlite(connectionString);
    }
);

if (args.Contains("--migrate", StringComparer.Ordinal))
{
    using var migrationHost = builder.Build();
    using var scope = migrationHost.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
    return;
}

builder.Services.AddSingleton(services =>
    BotSettings.FromConfiguration(services.GetRequiredService<IConfiguration>())
);
builder.Services.AddDiscordGateway(
    (options, services) =>
    {
        var settings = services.GetRequiredService<BotSettings>();
        options.Token = settings.Discord.BotToken;
        options.Intents = GatewayIntents.Guilds;
        options.AutoStartStop = settings.Discord.EnableGateway;
    }
);

var app = builder.Build();
if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("BotDb")))
    throw new InvalidOperationException("ConnectionStrings:BotDb is required.");
var settings = app.Services.GetRequiredService<BotSettings>();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet(
    "/health/ready",
    async (BotDbContext db, CancellationToken cancellationToken) =>
    {
        try
        {
            if (
                await db.Database.CanConnectAsync(cancellationToken)
                && !(await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any()
            )
                return Results.Ok(new { status = "ready" });
        }
        catch (Exception)
        {
            // A failed storage probe is reported through readiness, never through liveness.
        }

        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
);

var internalApi = app.MapGroup("/internal");
internalApi.AddEndpointFilter(
    async (context, next) =>
    {
        var header = context.HttpContext.Request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.Ordinal) || header.Length == prefix.Length)
            return Results.Unauthorized();

        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(header[prefix.Length..]));
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(settings.InternalApi.ServiceToken));
        if (!CryptographicOperations.FixedTimeEquals(supplied, expected))
            return Results.Unauthorized();

        return await next(context);
    }
);
internalApi.MapGet("/status", () => Results.Ok(new { status = "available" }));

await app.RunAsync();

public partial class Program;
