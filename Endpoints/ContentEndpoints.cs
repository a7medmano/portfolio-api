using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;
using PortfolioApi.Models;

namespace PortfolioApi.Endpoints;

/// <summary>One page of a collection, with the numbers a client needs to page through it.</summary>
/// <typeparam name="T">What one item looks like.</typeparam>
public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int Total,
    int TotalPages,
    bool HasNext,
    bool HasPrevious);

/// <summary>
/// The content the portfolio site renders. Two surfaces answer it: the unversioned routes the
/// deployed site already calls, which keep their original shape, and the versioned ones, where the
/// list routes gained pagination and filtering and refusals became problem documents.
/// </summary>
public static class ContentEndpoints
{
    /// <summary>The largest page a client may ask for.</summary>
    public const int MaximumPageSize = 50;

    /// <summary>Maps the unversioned routes the live site calls.</summary>
    public static void MapContentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api");

        group.MapGet("/content", async (AppDbContext db, CancellationToken cancellationToken) =>
            Results.Ok(await ContentPayloadAsync(db, cancellationToken)));

        group.MapGet("/projects", async (AppDbContext db, bool? featured, string? category, CancellationToken cancellationToken) =>
        {
            var query = db.Projects.AsNoTracking().AsQueryable();

            if (featured is true)
                query = query.Where(p => p.Featured);

            if (!string.IsNullOrWhiteSpace(category))
                query = query.Where(p => EF.Functions.ILike(p.Category, category.Trim()));

            var projects = await query.OrderBy(p => p.SortOrder).ToListAsync(cancellationToken);
            return Results.Ok(projects.Select(ToProjectDto));
        });

        group.MapGet("/projects/{slug}", async (string slug, AppDbContext db, CancellationToken cancellationToken) =>
        {
            var project = await db.Projects.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Slug == slug.Trim().ToLowerInvariant(), cancellationToken);

            return project is null
                ? Results.NotFound(new { error = "project_not_found", slug })
                : Results.Ok(ToProjectDto(project));
        });

        group.MapGet("/skills", async (AppDbContext db, bool? grouped, CancellationToken cancellationToken) =>
        {
            var skills = await db.Skills.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(cancellationToken);

            if (grouped is true)
                return Results.Ok(GroupSkills(skills));

            return Results.Ok(skills.Select(s => new { id = s.Id, name = s.Name, category = s.Category }));
        });

        group.MapGet("/services", async (AppDbContext db, CancellationToken cancellationToken) =>
        {
            var services = await db.Services.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(cancellationToken);
            return Results.Ok(services.Select(ToServiceDto));
        });
    }

    /// <summary>Maps the versioned content routes.</summary>
    public static RouteGroupBuilder MapVersionedContentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(string.Empty);
        group.MapGet("/content", async (AppDbContext db, CancellationToken cancellationToken) =>
            Results.Ok(await ContentPayloadAsync(db, cancellationToken)));

        group.MapGet("/projects", ListProjectsAsync);

        group.MapGet("/projects/{slug}", async (string slug, AppDbContext db, CancellationToken cancellationToken) =>
        {
            var wanted = slug.Trim().ToLowerInvariant();
            var project = await db.Projects.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Slug == wanted, cancellationToken);

            return project is null
                ? Results.Problem(
                    title: "Project not found",
                    detail: $"No project has the slug '{wanted}'.",
                    statusCode: StatusCodes.Status404NotFound,
                    extensions: new Dictionary<string, object?> { ["slug"] = wanted })
                : Results.Ok(ToProjectDto(project));
        });

        group.MapGet("/skills", async (AppDbContext db, bool? grouped, CancellationToken cancellationToken) =>
        {
            var skills = await db.Skills.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(cancellationToken);

            return grouped is true
                ? Results.Ok(GroupSkills(skills))
                : Results.Ok(skills.Select(s => new { id = s.Id, name = s.Name, category = s.Category }));
        });

        group.MapGet("/services", async (AppDbContext db, CancellationToken cancellationToken) =>
        {
            var services = await db.Services.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(cancellationToken);
            return Results.Ok(services.Select(ToServiceDto));
        });

        return group;
    }

    private static async Task<IResult> ListProjectsAsync(
        AppDbContext db,
        int? page,
        int? pageSize,
        bool? featured,
        string? category,
        string? q,
        string? sort,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        var wantedPage = page ?? 1;
        if (wantedPage < 1)
            errors["page"] = new[] { "Page must be 1 or greater." };

        var wantedSize = pageSize ?? 12;
        if (wantedSize < 1 || wantedSize > MaximumPageSize)
            errors["pageSize"] = new[] { $"Page size must be between 1 and {MaximumPageSize}." };

        var ordering = sort?.Trim().ToLowerInvariant() ?? "sortorder";
        if (ordering is not ("sortorder" or "title" or "-title" or "year" or "-year"))
            errors["sort"] = new[] { "Sort must be one of: sortOrder, title, -title, year, -year." };

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var query = db.Projects.AsNoTracking().AsQueryable();

        if (featured is true)
            query = query.Where(p => p.Featured);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var wanted = category.Trim().ToLowerInvariant();
            // Lower-casing both sides keeps this portable across providers, unlike ILike.
            query = query.Where(p => p.Category.ToLower() == wanted);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(p => p.Title.ToLower().Contains(term) || p.Summary.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);

        query = ordering switch
        {
            "title" => query.OrderBy(p => p.Title),
            "-title" => query.OrderByDescending(p => p.Title),
            "year" => query.OrderBy(p => p.Year).ThenBy(p => p.SortOrder),
            "-year" => query.OrderByDescending(p => p.Year).ThenBy(p => p.SortOrder),
            _ => query.OrderBy(p => p.SortOrder)
        };

        var items = await query
            .Skip((wantedPage - 1) * wantedSize)
            .Take(wantedSize)
            .ToListAsync(cancellationToken);

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)wantedSize);

        // A client that cannot read the body (a curl script, a spreadsheet import) still gets the
        // count from the headers.
        http.Response.Headers["X-Total-Count"] = total.ToString();

        return Results.Ok(new PagedResponse<object>(
            items.Select(ToProjectDto).Cast<object>().ToList(),
            wantedPage,
            wantedSize,
            total,
            totalPages,
            HasNext: wantedPage < totalPages,
            HasPrevious: wantedPage > 1));
    }

    private static async Task<object> ContentPayloadAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var projects = await db.Projects.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(cancellationToken);
        var skills = await db.Skills.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(cancellationToken);
        var services = await db.Services.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(cancellationToken);

        return new
        {
            projects = projects.Select(ToProjectDto),
            services = services.Select(ToServiceDto),
            skills = GroupSkills(skills)
        };
    }

    private static List<object> GroupSkills(IEnumerable<Skill> skills) =>
        skills
            .GroupBy(s => s.Category)
            .Select(g => (object)new
            {
                category = g.Key,
                items = g.OrderBy(s => s.SortOrder).Select(s => new { id = s.Id, name = s.Name }).ToList()
            })
            .ToList();

    private static object ToProjectDto(Project p) => new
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

    private static object ToServiceDto(Service s) => new
    {
        id = s.Id,
        slug = s.Slug,
        title = s.Title,
        description = s.Description,
        icon = s.Icon,
        bullets = s.Bullets
    };
}
