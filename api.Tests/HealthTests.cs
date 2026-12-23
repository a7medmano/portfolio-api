using System.Net;
using System.Text.Json;
using Xunit;

namespace PortfolioApi.Tests;

/// <summary>
/// The two endpoints a browser hits first and an uptime checker hits every ten minutes. Each test
/// names the failure it would catch: a root that drifts from its contract, a HEAD that answers 405
/// to a link preview, a health check that says "ok" without looking at the database.
/// </summary>
public sealed class HealthTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    /// <summary>Starts a host with its own empty database.</summary>
    public HealthTests() => _client = _factory.CreateClient();

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>Protects the shape the deploy proof and the site's first call read.</summary>
    [Fact]
    public async Task The_root_names_the_service_and_points_at_health()
    {
        var answer = await _client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal("portfolio-api", doc.RootElement.GetProperty("service").GetString());
        Assert.Equal("ok", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("/health", doc.RootElement.GetProperty("health").GetString());
    }

    /// <summary>
    /// Protects link previews and uptime checkers: a HEAD is a GET with the body thrown away, so it
    /// must answer 200 with no body rather than 405. The fix for this is a method rewrite before
    /// routing, and this test fails if that rewrite is moved or dropped.
    /// </summary>
    [Fact]
    public async Task Head_answers_like_get_without_a_body()
    {
        var request = new HttpRequestMessage(HttpMethod.Head, "/");
        var answer = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Empty(await answer.Content.ReadAsByteArrayAsync());
    }

    /// <summary>Protects the liveness contract: it reports the database, so a blind "ok" would fail.</summary>
    [Fact]
    public async Task Health_reports_the_database_as_up_when_it_answers()
    {
        var answer = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal("up", doc.RootElement.GetProperty("database").GetString());
        Assert.Equal("portfolio-api", doc.RootElement.GetProperty("service").GetString());
    }

    /// <summary>Protects readiness: it is the endpoint that should only pass when the database answers.</summary>
    [Fact]
    public async Task Readiness_is_200_when_the_database_answers()
    {
        var answer = await _client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal("ready", doc.RootElement.GetProperty("status").GetString());
    }
}
