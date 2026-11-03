using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace RustkinsDiscordBot.Infrastructure.Extensions;

public static class InfrastructureDatabaseExtensions
{
    public static async Task MigrateRustkinsBotDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BotDbContext>().Database.MigrateAsync();
    }
}
