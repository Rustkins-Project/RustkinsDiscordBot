using Microsoft.EntityFrameworkCore;
using RustkinsDiscordBot.Infrastructure;

namespace RustkinsDiscordBot.IntegrationTests;

internal sealed class SqliteTestDatabase(string name) : IDisposable, IAsyncDisposable
{
    private readonly string _path = Path.Combine(
        Path.GetTempPath(),
        $"rustkins-{name}-{Guid.NewGuid():N}.db"
    );

    public BotDbContext Context() =>
        new(
            new DbContextOptionsBuilder<BotDbContext>()
                .UseSqlite($"Data Source={_path};Pooling=False")
                .Options
        );

    public BotDbContext CreateContext() => Context();

    public async Task MigrateAsync()
    {
        await using var db = Context();
        await db.Database.MigrateAsync();
    }

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
