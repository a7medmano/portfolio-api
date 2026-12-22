using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;
using PortfolioApi.Endpoints;
using PortfolioApi.Seed;

var builder = WebApplication.CreateBuilder(args);

// Render (and most PaaS) inject PORT; bind to it explicitly.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port) && int.TryParse(port, out var parsedPort))
    builder.WebHost.UseUrls($"http://0.0.0.0:{parsedPort}");

var connectionString = DatabaseConnection.Resolve(builder.Configuration, builder.Environment);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(3)));

builder.Services.AddProblemDetails();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var allowedOrigins = SiteOrigins.Resolve(builder.Configuration);
builder.Services.AddCors(options =>
{
    options.AddPolicy("site", policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .SetPreflightMaxAge(TimeSpan.FromHours(10)));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("contact", context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseCors("site");
app.UseRateLimiter();

app.MapHealthEndpoints();
app.MapContentEndpoints();
app.MapContactEndpoints();

await StartupTasks.InitializeAsync(app);

app.Run();

/// <summary>The browser origins allowed to call this API.</summary>
public static class SiteOrigins
{
    private static readonly string[] Defaults =
    {
        "https://ahmedali.is-a.dev",
        "https://www.ahmedali.is-a.dev",
        "https://ahmed-ali-delta.vercel.app",
        "http://localhost:4200",
        "http://localhost:3000",
        "http://localhost:5173",
        "http://127.0.0.1:4200"
    };

    public static string[] Resolve(IConfiguration configuration)
    {
        var fromEnv = Environment.GetEnvironmentVariable("CORS_ORIGINS");
        if (!string.IsNullOrWhiteSpace(fromEnv))
            return fromEnv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var fromConfig = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
        if (fromConfig is { Length: > 0 })
            return fromConfig;

        return Defaults;
    }
}
