using Scalar.AspNetCore;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostApplicationExtensions
{
    public static WebApplication ConfigureRustkinsBotPipeline(this WebApplication app)
    {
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
