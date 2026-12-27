using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PortfolioApi.Data;

namespace PortfolioApi.Endpoints;

/// <summary>The health check tags this API routes on.</summary>
public static class HealthTags
{
    /// <summary>The process is up. No dependency is consulted, so a sleeping database cannot fail it.</summary>
    public const string Live = "live";

    /// <summary>Everything the API needs to answer a request, including the database.</summary>
    public const string Ready = "ready";
}

/// <summary>
/// Three questions, three endpoints: is the process alive, can it serve traffic, and what is the
/// deployment running. They are separate because a platform that restarts on a failed liveness
/// probe would otherwise restart a healthy container every time the database dozed off.
/// </summary>
public static class HealthEndpoints
{
    /// <summary>Registers the health endpoints.</summary>
    public static void MapHealthEndpoints(this WebApplication app)
    {
        app.MapGet("/", () => Results.Ok(new
        {
            service = "portfolio-api",
            status = "ok",
            health = "/health"
        }));

        // The summary an uptime checker and a person both read: it names the runtime and whether
        // Postgres answers, and it stays 200 while the process is up so the platform keeps the
        // container rather than killing it over a database that is merely asleep.
        app.MapGet("/health", async (AppDbContext db, ILogger<Program> logger) =>
        {
            var databaseUp = await TryPingAsync(db, logger);
            return Results.Ok(new
            {
                status = "ok",
                service = "portfolio-api",
                version = Version,
                // The runtime the container is actually on, not the one the csproj asks for: after a
                // framework upgrade those two can disagree, and only the deployed process knows.
                runtime = Environment.Version.ToString(),
                time = DateTimeOffset.UtcNow,
                database = databaseUp ? "up" : "down"
            });
        });

        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(HealthTags.Live)
        });

        // Readiness is the one that refuses traffic: a 503 here keeps a client from being sent to a
        // process that cannot reach its database.
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(HealthTags.Ready),
            ResponseWriter = WriteReadinessAsync
        });
    }


    /// <summary>
    /// What this deployment actually is. A health check says the process is up; this says which
    /// commit is up, which is the question that follows a deploy and cannot be answered from
    /// outside otherwise.
    /// </summary>
    public static RouteGroupBuilder MapVersionEndpoint(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(string.Empty);
        group.MapGet("/version", () => Results.Ok(new
        {
            service = "portfolio-api",
            version = Version,
            commit = Commit,
            runtime = Environment.Version.ToString(),
            environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production"
        }));

        return group;
    }

    /// <summary>The assembly version, so a client can tell two builds apart.</summary>
    public static string Version { get; } =
        typeof(HealthEndpoints).Assembly
            .GetCustomAttributes<AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion.Split('+')[0]
        ?? typeof(HealthEndpoints).Assembly.GetName().Version?.ToString()
        ?? "0.0.0";

    /// <summary>
    /// The commit this build came from. Render sets RENDER_GIT_COMMIT on every deploy; a local build
    /// falls back to what the SDK stamped in, and says so when it knows nothing.
    /// </summary>
    public static string Commit { get; } =
        FirstNonEmpty(
            Environment.GetEnvironmentVariable("GIT_COMMIT_SHA"),
            Environment.GetEnvironmentVariable("RENDER_GIT_COMMIT"),
            typeof(HealthEndpoints).Assembly.GetCustomAttributes<System.Reflection.AssemblyInformationalVersionAttribute>()
                .FirstOrDefault()?.InformationalVersion?.Split('+').LastOrDefault(),
            "unknown");

    private static string FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate)) ?? "unknown";

    /// <summary>
    /// The readiness body: the same two fields the earlier hand-written endpoint answered with, plus
    /// one entry per check so a 503 says which dependency failed instead of only that one did.
    /// </summary>
    private static Task WriteReadinessAsync(HttpContext context, HealthReport report)
    {
        var database = report.Entries.TryGetValue("database", out var entry) && entry.Status == HealthStatus.Healthy
            ? "up"
            : "down";

        var body = JsonSerializer.Serialize(new
        {
            status = report.Status == HealthStatus.Healthy ? "ready" : "degraded",
            database,
            checks = report.Entries.Select(pair => new
            {
                name = pair.Key,
                status = pair.Value.Status.ToString().ToLowerInvariant(),
                durationMs = Math.Round(pair.Value.Duration.TotalMilliseconds, 1)
            })
        });

        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(body);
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
