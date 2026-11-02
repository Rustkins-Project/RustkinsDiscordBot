using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Application;
using RustkinsDiscordBot.Infrastructure;
using Scalar.AspNetCore;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostApplicationExtensions
{
    public static async Task MigrateRustkinsBotDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
    }

    public static WebApplication ConfigureRustkinsBotPipeline(this WebApplication app)
    {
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

        return app;
    }
}
