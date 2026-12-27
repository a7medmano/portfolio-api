using System.Threading.RateLimiting;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PortfolioApi.Auth;
using PortfolioApi.Data;
using PortfolioApi.Endpoints;
using PortfolioApi.Infrastructure;
using PortfolioApi.Seed;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = LoggingSetup.Create(builder.Configuration, builder.Environment);
builder.Host.UseSerilog();

// Render (and most PaaS) inject PORT; bind to it explicitly.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port) && int.TryParse(port, out var parsedPort))
    builder.WebHost.UseUrls($"http://0.0.0.0:{parsedPort}");

var connectionString = DatabaseConnection.Resolve(builder.Configuration, builder.Environment);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(3)));

builder.Services.AddProblemDetails();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ContactLimits>();

// Auth configuration is read and validated here, so a missing signing key stops the boot instead
// of surfacing as a 500 on the first sign-in attempt.
builder.AddPortfolioAuth();
builder.Services.AddPortfolioAuthServices(builder.Configuration, builder.Environment);

// Liveness answers without the database; readiness is the one that refuses traffic when Postgres
// is away. The split is what stops the platform restarting a healthy container whose database is
// merely asleep.
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: new[] { HealthTags.Live })
    .AddDbContextCheck<AppDbContext>("database", tags: new[] { HealthTags.Ready });

builder.Services.AddOpenApi();

builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var allowedOrigins = SiteOrigins.Resolve(builder.Configuration);
builder.Services.AddCors(options =>
{
    options.AddPolicy("site", policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        // A cross-origin response hides every header the API does not name here, so the
        // browser could not read Retry-After and the site had to guess the wait.
        .WithExposedHeaders("Retry-After", "RateLimit-Limit", "RateLimit-Remaining", "RateLimit-Reset", "RateLimit-Policy", "X-Request-Id", "X-Total-Count")
        .SetPreflightMaxAge(TimeSpan.FromHours(10)));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // A refusal has to tell the caller when to come back: a bare 429 with no body and no
    // Retry-After leaves a client guessing.
    options.OnRejected = async (context, ct) =>
    {
        var response = context.HttpContext.Response;
        var retry = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after)
            ? (int)Math.Ceiling(after.TotalSeconds)
            : 600;
        response.Headers.RetryAfter = retry.ToString();
        response.Headers["RateLimit-Remaining"] = "0";
        response.Headers["RateLimit-Reset"] = retry.ToString();
        var body = System.Text.Json.JsonSerializer.Serialize(new
        {
            type = "https://httpstatuses.io/429",
            title = "Too many requests",
            status = StatusCodes.Status429TooManyRequests,
            detail = $"Too many attempts. Try again in {retry} seconds.",
            instance = context.HttpContext.Request.Path.Value,
            traceId = context.HttpContext.TraceIdentifier
        });
        response.ContentType = "application/problem+json";
        await response.WriteAsync(body, ct);
    };

    options.AddPolicy(RateLimitPolicies.Contact, context => RateLimitPartition.GetFixedWindowLimiter(
        // Cloudflare sits in front of this service, so the caller's address is CF-Connecting-IP;
        // the socket address would be the edge.
        partitionKey: Caller(context),
        factory: _ => new FixedWindowRateLimiterOptions
        {
            // Attempts, not accepted messages: a visitor who mistypes their address a few
            // times must not lose the ability to send. Accepted submissions are capped at
            // five per window inside the endpoint (ContactLimits).
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    // Sign-in, registration and the two code endpoints are the ones worth guessing at, so they get
    // a much tighter budget than the content routes: ten attempts a minute per caller.
    options.AddPolicy(RateLimitPolicies.Auth, context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: Caller(context),
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

var app = builder.Build();

app.UseMiddleware<RequestIdMiddleware>();

app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} answered {StatusCode} in {Elapsed:0.0000} ms";
    options.EnrichDiagnosticContext = (diagnostics, http) =>
    {
        diagnostics.Set("RequestId", http.TraceIdentifier);
        diagnostics.Set("ClientIp", http.Connection.RemoteIpAddress?.ToString());
    };
});

app.UseForwardedHeaders();

// The other five services answer HEAD on their GET routes; this one refused it with 405.
// Route a HEAD as a GET and throw the body away.
app.Use(async (ctx, next) =>
{
    if (HttpMethods.IsHead(ctx.Request.Method))
    {
        ctx.Request.Method = HttpMethods.Get;
        // Routing has already picked an endpoint by now, so drop it and let it match again
        // as a GET; the body is written to a null stream so only the headers go out.
        ctx.SetEndpoint(null);
        ctx.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(Stream.Null));
    }
    await next();
});

// Response headers every browser should see on every answer.
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["Referrer-Policy"] = "no-referrer";
    h["X-Frame-Options"] = "DENY";
    h["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    if (!ctx.Request.Path.StartsWithSegments("/swagger"))
        h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    await next();
});

app.UseExceptionHandler();
// A status code with no body still leaves the client something to read: the same problem document
// every other refusal uses.
app.UseStatusCodePages();
// Routing runs explicitly here so the HEAD rewrite above happens first: WebApplication would
// otherwise insert UseRouting before it and the method change would arrive too late.
app.UseRouting();
app.UseCors("site");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthEndpoints();

// The contract, generated from the endpoints themselves: /openapi/v1.json is the document and
// /swagger is the page a reviewer can call it from.
app.MapOpenApi();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "portfolio-api v1");
    options.RoutePrefix = "swagger";
    options.DocumentTitle = "portfolio-api";
});

// The unversioned paths the deployed portfolio site already calls. They keep answering exactly as
// they did; the versioned surface below is where the contract is allowed to change.
app.MapContentEndpoints();
app.MapContactEndpoints();

var versioned = app.NewVersionedApi("portfolio");
// A literal segment rather than {version:apiVersion}: the document has to name the URL a
// client actually calls. The version is still metadata, and the reader falls back to v1.
var v1 = versioned.MapGroup("/api/v1").HasApiVersion(1, 0);

v1.MapAuthEndpoints().WithTags("Auth");
v1.MapAccountEndpoints().WithTags("Accounts");
v1.MapVersionedContentEndpoints().WithTags("Content");
v1.MapVersionEndpoint().WithTags("Version");

// The test host replaces the database and seeds its own rows, so migrations and seeding are
// skipped when the environment is Testing. Production never uses that name.
if (!app.Environment.IsEnvironment("Testing"))
    await StartupTasks.InitializeAsync(app);

app.Run();

/// <summary>The rate limiter policy names, so a route and its registration cannot drift apart.</summary>
public static class RateLimitPolicies
{
    /// <summary>Attempts on the contact form, per caller and window.</summary>
    public const string Contact = "contact";

    /// <summary>Attempts on sign-in, registration and the emailed-code endpoints.</summary>
    public const string Auth = "auth";
}

/// <summary>The entry point, named so the test project can host it in process.</summary>
public partial class Program
{
    private static string Caller(HttpContext context) =>
        context.Request.Headers["CF-Connecting-IP"].ToString() is { Length: > 0 } cf
            ? cf
            : context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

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

    /// <summary>Reads CORS_ORIGINS, then Cors:AllowedOrigins, then the known portfolio origins.</summary>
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
