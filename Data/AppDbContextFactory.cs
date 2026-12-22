using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PortfolioApi.Data;

/// <summary>Used only by `dotnet ef` at design time so migrations can be generated without a live database.</summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=portfolio_api;Username=postgres;Password=postgres")
            .Options;
        return new AppDbContext(options);
    }
}
