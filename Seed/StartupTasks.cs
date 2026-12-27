using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;

namespace PortfolioApi.Seed;

/// <summary>Work the API does once at boot: migrate, seed, backfill.</summary>
public static class StartupTasks
{
    /// <summary>Applies migrations and seeds an empty database; skipped in the Testing environment.</summary>
    public static async Task InitializeAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

        await ApplyMigrationsAsync(db, logger);
        await EnsureSeededAsync(db, logger);
        await BackfillProjectContentAsync(db, logger);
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

    /// <summary>
    /// Brings existing project rows up to the content the site renders: the fields added
    /// for the portfolio wiring, and the slug spelling the live site uses. Idempotent, and
    /// it touches only the projects table — the contact endpoint is untouched.
    /// </summary>
    private static async Task BackfillProjectContentAsync(AppDbContext db, ILogger logger)
    {
        var projects = await db.Projects.ToListAsync();
        if (projects.Count == 0)
            return;

        var updated = 0;
        foreach (var seed in SeedData.Projects)
        {
            var row = projects.FirstOrDefault(p => p.Slug == seed.Slug)
                      ?? projects.FirstOrDefault(p => p.Slug.Replace("-", string.Empty) == seed.Slug.Replace("-", string.Empty));
            if (row is null)
                continue;

            var changed = false;
            void Set<T>(T current, T wanted, Action<T> assign)
            {
                if (EqualityComparer<T>.Default.Equals(current, wanted)) return;
                assign(wanted);
                changed = true;
            }

            Set(row.Slug, seed.Slug, v => row.Slug = v);
            Set(row.RepoUrl, seed.RepoUrl, v => row.RepoUrl = v);
            Set(row.SummaryAr, seed.SummaryAr, v => row.SummaryAr = v);
            Set(row.AltText, seed.AltText, v => row.AltText = v);
            Set(row.AltTextAr, seed.AltTextAr, v => row.AltTextAr = v);
            Set(row.AriaLabel, seed.AriaLabel, v => row.AriaLabel = v);
            Set(row.AriaLabelAr, seed.AriaLabelAr, v => row.AriaLabelAr = v);
            Set(row.PreviewUrl, seed.PreviewUrl, v => row.PreviewUrl = v);
            Set(string.Join("|", row.FeaturesEn), string.Join("|", seed.FeaturesEn), _ => row.FeaturesEn = seed.FeaturesEn);
            Set(string.Join("|", row.FeaturesAr), string.Join("|", seed.FeaturesAr), _ => row.FeaturesAr = seed.FeaturesAr);

            if (changed) updated += 1;
        }

        if (updated > 0)
        {
            await db.SaveChangesAsync();
            logger.LogInformation("Project content backfilled on {Count} rows", updated);
        }
    }
}
