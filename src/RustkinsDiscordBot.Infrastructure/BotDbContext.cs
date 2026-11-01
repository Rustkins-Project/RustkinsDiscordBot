using Microsoft.EntityFrameworkCore;

namespace RustkinsDiscordBot.Infrastructure;

// D0 establishes the migration boundary. Feature tables are added with their use cases.
public sealed class BotDbContext(DbContextOptions<BotDbContext> options) : DbContext(options);
