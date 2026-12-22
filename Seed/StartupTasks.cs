using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;

namespace PortfolioApi.Seed;

public static class StartupTasks
{
    public static async Task InitializeAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

        await ApplyMigrationsAsync(db, logger);
        await EnsureSeededAsync(db, logger);
    }

    private static async Task ApplyMigrationsAsync(AppDbContext db, ILogger logger)
    {
        const int attempts = 10;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                await db.Database.MigrateAsync();
                logger.LogInformation("Database migrations applied");
                return;
            }
            catch (Exception ex) when (attempt < attempts)
            {
                logger.LogWarning(ex, "Migration attempt {Attempt}/{Attempts} failed, retrying in 3s", attempt, attempts);
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }

        // Last attempt: let the failure surface.
        await db.Database.MigrateAsync();
    }

    private static async Task EnsureSeededAsync(AppDbContext db, ILogger logger)
    {
        var seeded = false;

        if (!await db.Services.AnyAsync())
        {
            db.Services.AddRange(SeedData.Services);
            seeded = true;
        }

        if (!await db.Projects.AnyAsync())
        {
            db.Projects.AddRange(SeedData.Projects);
            seeded = true;
        }

        if (!await db.Skills.AnyAsync())
        {
            var order = 1;
            foreach (var (category, names) in SeedData.Skills)
            {
                foreach (var name in names)
                {
                    db.Skills.Add(new Models.Skill
                    {
                        Name = name,
                        Category = category,
                        SortOrder = order++
                    });
                }
            }

            seeded = true;
        }

        if (!seeded)
            return;

        await db.SaveChangesAsync();
        logger.LogInformation("Seed content written");
    }
}
