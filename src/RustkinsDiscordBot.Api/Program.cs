using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetCord.Gateway;
using NetCord.Hosting.Gateway;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Api.Security;
using RustkinsDiscordBot.Application;
using RustkinsDiscordBot.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

builder
    .Services.AddOptions<DatabaseOptions>()
    .BindConfiguration("ConnectionStrings")
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.BotDb),
        "ConnectionStrings:BotDb is required."
    )
    .ValidateOnStart();
builder
    .Services.AddOptions<DiscordOptions>()
    .BindConfiguration(DiscordOptions.SectionName)
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.BotToken),
        "Discord:BotToken is required."
    )
    .ValidateOnStart();
builder
    .Services.AddOptions<InternalApiOptions>()
    .BindConfiguration(InternalApiOptions.SectionName)
    .Validate(
        options => options.ServiceToken.Length >= 32,
        "InternalApi:ServiceToken must contain at least 32 characters."
    )
    .ValidateOnStart();
builder.Services.AddOptions<TeamOptions>().BindConfiguration(TeamOptions.SectionName);
builder.Services.AddSingleton(services => new TeamDirectory(
    services
        .GetRequiredService<IOptions<TeamOptions>>()
        .Value.Users.Select(user => new TeamMemberInput(user.DiscordId, user.GitHubLogin))
));

builder.Services.AddDbContext<BotDbContext>(
    (services, options) =>
        options.UseSqlite(services.GetRequiredService<IOptions<DatabaseOptions>>().Value.BotDb)
);
builder.Services.AddDiscordGateway(
    (options, services) =>
    {
        var discord = services.GetRequiredService<IOptions<DiscordOptions>>().Value;
        options.Token = discord.BotToken;
        options.Intents = GatewayIntents.Guilds;
        options.AutoStartStop = discord.EnableGateway;
    }
);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder
    .Services.AddAuthentication(ServiceTokenAuthenticationHandler.SchemeName)
    .AddScheme<
        Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions,
        ServiceTokenAuthenticationHandler
    >(ServiceTokenAuthenticationHandler.SchemeName, _ => { });
builder
    .Services.AddAuthorizationBuilder()
    .AddPolicy(SecurityPolicies.McpService, policy => policy.RequireAuthenticatedUser());

var app = builder.Build();

if (args.Contains("--migrate", StringComparer.Ordinal))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
    return;
}

_ = app.Services.GetRequiredService<TeamDirectory>();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.DisableAgent());
}

await app.RunAsync();

public partial class Program;
