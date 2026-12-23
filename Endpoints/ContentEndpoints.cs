using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;

namespace PortfolioApi.Endpoints;

public static class ContentEndpoints
{
    public static void MapContentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api");

        // One call for the whole site payload.
        group.MapGet("/content", async (AppDbContext db) =>
        {
            var projects = await db.Projects.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync();
            var skills = await db.Skills.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
            var services = await db.Services.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();

            return Results.Ok(new
            {
                projects = projects.Select(ToProjectDto),
                services = services.Select(ToServiceDto),
                skills = skills
                    .GroupBy(s => s.Category)
                    .Select(g => new
                    {
                        category = g.Key,
                        items = g.OrderBy(s => s.SortOrder).Select(s => new { id = s.Id, name = s.Name }).ToList()
                    })
                    .ToList()
            });
        });

        group.MapGet("/projects", async (AppDbContext db, bool? featured, string? category) =>
        {
            var query = db.Projects.AsNoTracking().AsQueryable();

            if (featured is true)
                query = query.Where(p => p.Featured);

            if (!string.IsNullOrWhiteSpace(category))
                query = query.Where(p => EF.Functions.ILike(p.Category, category.Trim()));

            var projects = await query.OrderBy(p => p.SortOrder).ToListAsync();
            return Results.Ok(projects.Select(ToProjectDto));
        });

        group.MapGet("/projects/{slug}", async (string slug, AppDbContext db) =>
        {
            var project = await db.Projects.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Slug == slug.Trim().ToLowerInvariant());

            return project is null
                ? Results.NotFound(new { error = "project_not_found", slug })
                : Results.Ok(ToProjectDto(project));
        });

        group.MapGet("/skills", async (AppDbContext db, bool? grouped) =>
        {
            var skills = await db.Skills.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();

            if (grouped is true)
                return Results.Ok(skills
                    .GroupBy(s => s.Category)
                    .Select(g => new
                    {
                        category = g.Key,
                        items = g.OrderBy(s => s.SortOrder).Select(s => new { id = s.Id, name = s.Name }).ToList()
                    })
                    .ToList());

            return Results.Ok(skills.Select(s => new { id = s.Id, name = s.Name, category = s.Category }));
        });

        group.MapGet("/services", async (AppDbContext db) =>
        {
            var services = await db.Services.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
            return Results.Ok(services.Select(ToServiceDto));
        });
    }

    private static object ToProjectDto(Models.Project p) => new
    {
        id = p.Id,
        slug = p.Slug,
        title = p.Title,
        summary = p.Summary,
        description = p.Description,
        category = p.Category,
        techStack = p.TechStack,
        imageUrl = p.ImageUrl,
        liveUrl = p.LiveUrl,
        repoUrl = p.RepoUrl,
        summaryAr = p.SummaryAr,
        alt = p.AltText,
        altAr = p.AltTextAr,
        ariaLabel = p.AriaLabel,
        ariaLabelAr = p.AriaLabelAr,
        features = p.FeaturesEn,
        featuresAr = p.FeaturesAr,
        previewUrl = p.PreviewUrl,
        featured = p.Featured,
        year = p.Year
    };

    private static object ToServiceDto(Models.Service s) => new
    {
        id = s.Id,
        slug = s.Slug,
        title = s.Title,
        description = s.Description,
        icon = s.Icon,
        bullets = s.Bullets
    };
}
