using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;

namespace PortfolioApi.Endpoints;

public static class HealthEndpoints
{
    public static void MapHealthEndpoints(this WebApplication app)
    {
        app.MapGet("/", () => Results.Ok(new
        {
            service = "portfolio-api",
            status = "ok",
            health = "/health"
        }));

        // Liveness: always 200 when the process is up; the database state is reported alongside.
        app.MapGet("/health", async (AppDbContext db, ILogger<Program> logger) =>
        {
            var databaseUp = await TryPingAsync(db, logger);
            return Results.Ok(new
            {
                status = "ok",
                service = "portfolio-api",
                version = "1.0.0",
                // The runtime the container is actually on, not the one the csproj asks for: after a
                // framework upgrade those two can disagree, and only the deployed process knows.
                runtime = Environment.Version.ToString(),
                time = DateTimeOffset.UtcNow,
                database = databaseUp ? "up" : "down"
            });
        });

        // Readiness: 200 only when the database answers.
        app.MapGet("/health/ready", async (AppDbContext db, ILogger<Program> logger) =>
        {
            var databaseUp = await TryPingAsync(db, logger);
            return databaseUp
                ? Results.Ok(new { status = "ready", database = "up" })
                : Results.Json(new { status = "degraded", database = "down" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        });
    }

    private static async Task<bool> TryPingAsync(AppDbContext db, ILogger logger)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            return await db.Database.CanConnectAsync(cts.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Database ping failed");
            return false;
        }
    }
}
