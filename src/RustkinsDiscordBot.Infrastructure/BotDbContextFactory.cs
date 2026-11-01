using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RustkinsDiscordBot.Infrastructure;

public sealed class BotDbContextFactory : IDesignTimeDbContextFactory<BotDbContext>
{
    public BotDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__BotDb") ?? "Data Source=bot.db";
        var options = new DbContextOptionsBuilder<BotDbContext>()
            .UseSqlite(connectionString)
            .Options;
        return new BotDbContext(options);
    }
}
