using LaptopStaff.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Seed;

public static class DatabaseCommands
{
    /// <summary>
    /// migrate: apply migrations. seed: migrate, then add demo data if the database is empty.
    /// reset: drop, migrate and seed (Development/Testing only, or Seed:AllowReset=true).
    /// </summary>
    public static async Task<int> RunAsync(WebApplication app, string command)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<StoreDbContext>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Database");

        switch (command)
        {
            case "migrate":
                await db.Database.MigrateAsync();
                logger.LogInformation("Migrations applied.");
                return 0;
            case "seed":
                await db.Database.MigrateAsync();
                await services.GetRequiredService<DemoSeeder>().SeedAsync();
                return 0;
            case "reset":
                var env = services.GetRequiredService<IHostEnvironment>();
                if (!env.IsDevelopment() && !env.IsEnvironment("Testing") && !app.Configuration.GetValue<bool>("Seed:AllowReset"))
                {
                    logger.LogError("Refusing to reset a {Environment} database. Set Seed:AllowReset=true for a demo server.", env.EnvironmentName);
                    return 2;
                }
                await db.Database.EnsureDeletedAsync();
                await db.Database.MigrateAsync();
                await services.GetRequiredService<DemoSeeder>().SeedAsync();
                logger.LogInformation("Database reset with demo data.");
                return 0;
            default:
                logger.LogError("Unknown command '{Command}'. Use: db migrate | db seed | db reset", command);
                return 1;
        }
    }
}
