using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PortfolioApi.Data;

/// <summary>Used only by `dotnet ef` at design time so migrations can be generated without a live database.</summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    /// <summary>Builds a context for `dotnet ef`; the design-time tool never reaches the deployed database.</summary>
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=portfolio_api;Username=postgres;Password=postgres")
            .Options;
        return new AppDbContext(options);
    }
}
