using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetCord.Gateway;
using NetCord.Hosting.Gateway;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Api.PullRequests;
using RustkinsDiscordBot.Api.Security;
using RustkinsDiscordBot.Application;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.PullRequests;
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
        options =>
            !string.IsNullOrWhiteSpace(options.BotToken)
            && options.GuildId > 0
            && options.Channels.PullRequests > 0,
        "Discord bot token, guild and pull request channel are required."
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
builder
    .Services.AddOptions<GitHubOptions>()
    .BindConfiguration(GitHubOptions.SectionName)
    .Validate(
        options =>
            options.AppId > 0
            && options.InstallationId > 0
            && !string.IsNullOrWhiteSpace(options.PrivateKeyPath)
            && !string.IsNullOrWhiteSpace(options.WebhookSecret)
            && options.AllowedRepositories.Count > 0,
        "GitHub App configuration is required."
    )
    .ValidateOnStart();
builder
    .Services.AddOptions<PullRequestOptions>()
    .BindConfiguration(PullRequestOptions.SectionName)
    .Validate(
        options =>
            options.ReminderDelayHours > 0
            && options.ReminderIntervalHours > 0
            && options.MaxAutomaticReminders >= 0,
        "Pull request reminder settings are invalid."
    )
    .ValidateOnStart();
builder.Services.AddSingleton(services => new TeamDirectory(
    services
        .GetRequiredService<IOptions<TeamOptions>>()
        .Value.Users.Select(user => new TeamMemberInput(user.DiscordId, user.GitHubLogin))
));

builder.Services.AddDbContext<BotDbContext>(
    (services, options) =>
        options.UseSqlite(services.GetRequiredService<IOptions<DatabaseOptions>>().Value.BotDb)
);
builder.Services.AddScoped<IPullRequestStore, SqlitePullRequestStore>();
builder.Services.AddScoped<PullRequestCoordinator>();
builder.Services.AddScoped<IPullRequestMessages, DiscordPullRequestMessages>();
builder.Services.AddHttpClient<IPullRequestSource, GitHubPullRequestSource>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RustkinsDiscordBot/1.0");
});
builder.Services.AddHostedService<PullRequestWorker>();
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
