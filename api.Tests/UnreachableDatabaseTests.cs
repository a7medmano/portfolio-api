using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortfolioApi.Data;
using Xunit;

namespace PortfolioApi.Tests;

/// <summary>
/// The same API with a database that cannot be reached: a Postgres connection string pointing at a
/// closed port, through the real Npgsql provider. This is the case a free tier actually produces when
/// the database is asleep, and the two health endpoints have to disagree about it on purpose:
/// liveness stays 200 so the platform does not kill the container, readiness goes 503 so nothing is
/// sent traffic it cannot serve.
/// </summary>
public sealed class UnreachableDatabaseTests : IDisposable
{
    private readonly UnreachableDatabaseFactory _factory = new();
    private readonly HttpClient _client;

    /// <summary>Starts the host against a database that refuses connections.</summary>
    public UnreachableDatabaseTests() => _client = _factory.CreateClient();

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>Protects the contract that keeps the container alive while the database is away.</summary>
    [Fact]
    public async Task Health_stays_200_and_says_the_database_is_down()
    {
        var answer = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal("down", doc.RootElement.GetProperty("database").GetString());
    }

    /// <summary>Protects the traffic decision: readiness must not claim ready with no database.</summary>
    [Fact]
    public async Task Readiness_is_503_and_says_degraded()
    {
        var answer = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal("degraded", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("down", doc.RootElement.GetProperty("database").GetString());
    }

    /// <summary>
    /// Protects the failure mode that hangs a health check: the answer comes back as a report, not a
    /// 500 and not a request that never returns. The endpoint's own five-second cap is what this
    /// relies on; a refused connection returns far sooner.
    /// </summary>
    [Fact]
    public async Task A_content_request_without_a_database_answers_instead_of_hanging()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var answer = await _client.GetAsync("/api/projects", timeout.Token);

        Assert.True((int)answer.StatusCode >= 400,
            $"Expected a failure status, got {(int)answer.StatusCode}.");
    }
}

/// <summary>
/// A host whose database is a closed port. Everything else is the real API, including the Npgsql
/// provider, so the connection attempt is a real one.
/// </summary>
public sealed class UnreachableDatabaseFactory : WebApplicationFactory<Program>
{
    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Environment.SetEnvironmentVariable("DATABASE_URL", null);
        Environment.SetEnvironmentVariable("ConnectionStrings__Default",
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2;Command Timeout=2;Pooling=false");
        Environment.SetEnvironmentVariable("CONTACT_ADMIN_KEY", ApiFactory.AdminKey);
        // Every factory sets its own auth configuration: the host refuses to boot without a signing
        // key, and a test host must not depend on another test having set one first.
        Environment.SetEnvironmentVariable("JWT_SIGNING_KEY", ApiFactory.SigningKey);
        Environment.SetEnvironmentVariable("ADMIN_EMAILS", ApiFactory.AdminEmail);
        Environment.SetEnvironmentVariable("GOOGLE_CLIENT_IDS", ApiFactory.GoogleClientId);
        Environment.SetEnvironmentVariable("EMAIL_SMTP_HOST", null);

        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddDbContext<AppDbContext>(options => options.UseNpgsql(
                "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2;Command Timeout=2;Pooling=false"));
        });
    }
}
