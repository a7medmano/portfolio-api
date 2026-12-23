using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortfolioApi.Data;
using PortfolioApi.Models;

namespace PortfolioApi.Tests;

/// <summary>
/// Hosts the real API in process against an in-memory database. One factory is one database, so a
/// row a test wrote can never be the reason another test passes.
///
/// The startup tasks are skipped: they run Postgres migrations, and there is no Postgres here. The
/// rows a test needs are seeded by the test itself, which also makes the expectation readable in
/// the test instead of hidden in a seeder.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>The admin key the host is given, so a test can prove both the refusal and the read.</summary>
    public const string AdminKey = "test-admin-key-not-a-real-one";

    /// <summary>
    /// Never dialled: the database is replaced below. Program still resolves a connection string
    /// while it builds, so it has to be present and well formed.
    /// </summary>
    protected const string PlaceholderConnection =
        "Host=127.0.0.1;Port=5432;Database=unused;Username=unused;Password=unused";

    private readonly string _databaseName = $"portfolio-tests-{Guid.NewGuid():N}";

    /// <summary>Sets what the API reads from the environment before the host is built.</summary>
    public ApiFactory()
    {
        Environment.SetEnvironmentVariable("DATABASE_URL", null);
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", PlaceholderConnection);
        Environment.SetEnvironmentVariable("CONTACT_ADMIN_KEY", AdminKey);
        Environment.SetEnvironmentVariable("CORS_ORIGINS", null);
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(_databaseName));
        });
    }

    /// <summary>
    /// The rows the content tests read: two projects (one featured), one service, two skills in
    /// different categories. Deliberately small and fixed, so an assertion can name an exact value.
    /// </summary>
    public void SeedContent()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.Projects.AddRange(
            new Project
            {
                Slug = "gameverse",
                Title = "GameVerse",
                Summary = "A games store.",
                Description = "A store with a cart.",
                Category = "web",
                TechStack = new[] { "C#", "Angular" },
                FeaturesEn = new[] { "Cart", "Checkout" },
                FeaturesAr = new[] { "سلة", "دفع" },
                SummaryAr = "متجر ألعاب.",
                Featured = true,
                Year = 2025,
                SortOrder = 1
            },
            new Project
            {
                Slug = "weather-app",
                Title = "Weather",
                Summary = "A three-day forecast.",
                Description = "Cached forecasts.",
                Category = "web",
                TechStack = new[] { "C#" },
                Featured = false,
                Year = 2025,
                SortOrder = 2
            });

        db.Services.Add(new Service
        {
            Slug = "backend",
            Title = "Backend",
            Description = "APIs that hold up.",
            Icon = "server",
            Bullets = new[] { "C#", "Postgres" },
            SortOrder = 1
        });

        db.Skills.AddRange(
            new Skill { Name = "C#", Category = "Languages", SortOrder = 1 },
            new Skill { Name = "Angular", Category = "Frameworks", SortOrder = 2 });

        db.SaveChanges();
    }

    /// <summary>
    /// Reads through the same database the host writes to, for assertions about rows. The scope is
    /// left open on purpose: disposing it would dispose the context the caller is about to read.
    /// </summary>
    public AppDbContext OpenDatabase()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }
}
