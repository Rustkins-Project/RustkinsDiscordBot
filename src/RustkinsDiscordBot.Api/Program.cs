using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetCord.Gateway;
using NetCord.Hosting.Gateway;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.ContinuousIntegration;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Api.Monitoring;
using RustkinsDiscordBot.Api.PullRequests;
using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Api.Retention;
using RustkinsDiscordBot.Api.Security;
using RustkinsDiscordBot.Application;
using RustkinsDiscordBot.Application.ContinuousIntegration;
using RustkinsDiscordBot.Application.Monitoring;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Infrastructure;
using RustkinsDiscordBot.Infrastructure.ContinuousIntegration;
using RustkinsDiscordBot.Infrastructure.GitHub;
using RustkinsDiscordBot.Infrastructure.Monitoring;
using RustkinsDiscordBot.Infrastructure.PullRequests;
using RustkinsDiscordBot.Infrastructure.Questions;
using RustkinsDiscordBot.Infrastructure.Retention;
using Scalar.AspNetCore;
using RustkinsDiscordBot.Application.ContinuousIntegration.Contracts;
using RustkinsDiscordBot.Application.Monitoring.Contracts;
using RustkinsDiscordBot.Application.PullRequests.Contracts;
using RustkinsDiscordBot.Application.Questions.Contracts;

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
            && options.Channels.PullRequests > 0
            && options.Channels.AgentQuestions > 0
            && options.Channels.CiAlerts > 0
            && options.Channels.Infrastructure > 0,
        "Discord bot token, guild, pull request, question, CI and infrastructure channels are required."
    )
    .ValidateOnStart();
builder
    .Services.AddOptions<InternalApiOptions>()
    .BindConfiguration(InternalApiOptions.SectionName)
    .Validate(
        options =>
            options.ServiceToken.Length >= 32
            && options.Clients.Count > 0
            && options.Clients.All(client =>
                client.Token.Length >= 32 && !string.IsNullOrWhiteSpace(client.GitHubLogin)
            )
            && options
                .Clients.Select(client => client.Token)
                .Distinct(StringComparer.Ordinal)
                .Count() == options.Clients.Count
            && options.Clients.All(client => client.Token != options.ServiceToken)
            && options.MaxQuestionsPerHour > 0,
        "InternalApi service token and at least one unique AI client credential are required."
    )
    .ValidateOnStart();
builder.Services.AddOptions<TeamOptions>().BindConfiguration(TeamOptions.SectionName);
builder
    .Services.AddOptions<RetentionOptions>()
    .BindConfiguration(RetentionOptions.SectionName)
    .Validate(
        options =>
            options.ClosedPrDays > 0
            && options.WebhookDeliveryDays > 0
            && options.NotificationHistoryDays > 0
            && options.AuditDays > 0
            && options.QuestionsDays >= 0,
        "Retention periods are invalid."
    )
    .ValidateOnStart();
builder
    .Services.AddOptions<MonitoringOptions>()
    .BindConfiguration(MonitoringOptions.SectionName)
    .Validate(
        options =>
            options.RunnerPollMinutes > 0
            && options.RunnerOfflineConsecutiveChecks > 0
            && options.QueuedJobThresholdMinutes > 0
            && options.Runners.All(runner =>
                runner.Id > 0
                && !string.IsNullOrWhiteSpace(runner.Organization)
                && runner.Organization.All(character =>
                    char.IsAsciiLetterOrDigit(character) || character == '-'
                )
            )
            && options
                .Runners.Select(runner => $"{runner.Organization.ToUpperInvariant()}:{runner.Id}")
                .Distinct(StringComparer.Ordinal)
                .Count() == options.Runners.Count,
        "GitHub monitoring configuration is invalid."
    )
    .ValidateOnStart();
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
builder.Services.AddScoped<IQuestionStore, SqliteQuestionStore>();
builder.Services.AddScoped<IWorkflowStore, SqliteWorkflowStore>();
builder.Services.AddScoped<IInfrastructureStore, SqliteInfrastructureStore>();
builder.Services.AddScoped<IGitHubMonitoringSource, GitHubMonitoringSource>();
builder.Services.AddScoped<SqliteRetentionStore>();
builder.Services.AddScoped<IInfrastructureMessages, DiscordInfrastructureMessages>();
builder.Services.AddScoped<MonitoringCoordinator>();
builder.Services.AddScoped<QuestionWorkflow>();
builder.Services.AddScoped<WorkflowCoordinator>();
builder.Services.AddScoped<PullRequestCoordinator>();
builder.Services.AddScoped<IPullRequestMessages, DiscordPullRequestMessages>();
builder.Services.AddScoped<IQuestionMessages, DiscordQuestionMessages>();
builder.Services.AddScoped<IWorkflowMessages, DiscordWorkflowMessages>();
builder.Services.AddScoped<IWorkflowJobs, GitHubWorkflowJobs>();
builder.Services.AddHostedService<QuestionWorker>();
builder.Services.AddHostedService<WorkflowWorker>();
builder.Services.AddHostedService<MonitoringWorker>();
builder.Services.AddHostedService<RetentionWorker>();
builder.Services.AddHostedService<QuestionCommandRegistrar>();
builder.Services.AddGatewayHandler<AnswerInteractionHandler>();
builder.Services.AddHttpClient<GitHubApiClient>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RustkinsDiscordBot/1.0");
});
builder.Services.AddScoped<IPullRequestSource, GitHubPullRequestSource>();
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
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(
        "QuestionCreation",
        context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = context
                        .RequestServices.GetRequiredService<IOptions<InternalApiOptions>>()
                        .Value.MaxQuestionsPerHour,
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }
            )
    );
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context
            .HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
            .WriteAsync(
                new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = ApiProblem.Create(
                        context.HttpContext,
                        429,
                        "Question rate limit reached",
                        "rate_limited"
                    ),
                }
            );
    };
});
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder
    .Services.AddAuthentication(ServiceTokenAuthenticationHandler.SchemeName)
    .AddScheme<
        Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions,
        ServiceTokenAuthenticationHandler
    >(ServiceTokenAuthenticationHandler.SchemeName, _ => { });
builder
    .Services.AddAuthorizationBuilder()
    .AddPolicy(SecurityPolicies.InternalApi, policy => policy.RequireAuthenticatedUser())
    .AddPolicy(SecurityPolicies.AiClient, policy => policy.RequireClaim("ai_client", "true"));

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
app.UseRateLimiter();
app.MapControllers();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.DisableAgent());
}

await app.RunAsync();

public partial class Program;
