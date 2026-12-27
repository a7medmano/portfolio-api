using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PortfolioApi.Data;
using PortfolioApi.Models;
using Xunit;

namespace PortfolioApi.Tests;

/// <summary>
/// The rules that apply to the API rather than to one feature: what a version means, what a page
/// is, what a refusal looks like, and how a request can be found again in the log. Each test names
/// the failure it would catch.
/// </summary>
public sealed class ApiStandardsTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    /// <summary>Starts a host with its own empty database.</summary>
    public ApiStandardsTests() => _client = _factory.CreateClient();

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>Protects paging: a client asks for a page and gets that page, with the count it needs to ask for the next one.</summary>
    [Fact]
    public async Task The_versioned_project_list_is_paginated()
    {
        SeedFiveProjects();

        var answer = await _client.GetAsync("/api/v1/projects?page=2&pageSize=2");

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("5", Assert.Single(answer.Headers.GetValues("X-Total-Count")));

        using var page = await JsonAsync(answer);
        Assert.Equal(2, page.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(5, page.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(3, page.RootElement.GetProperty("totalPages").GetInt32());
        Assert.True(page.RootElement.GetProperty("hasNext").GetBoolean());
        Assert.True(page.RootElement.GetProperty("hasPrevious").GetBoolean());
    }

    /// <summary>Protects the end of the list: asking past the last page is an empty page, not an error and not a repeat.</summary>
    [Fact]
    public async Task Paging_past_the_end_returns_no_items()
    {
        SeedFiveProjects();

        var answer = await _client.GetAsync("/api/v1/projects?page=9&pageSize=2");

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var page = await JsonAsync(answer);
        Assert.Equal(0, page.RootElement.GetProperty("items").GetArrayLength());
        Assert.False(page.RootElement.GetProperty("hasNext").GetBoolean());
    }

    /// <summary>Protects the server from a page size that would read the whole table.</summary>
    [Theory]
    [InlineData("pageSize=500", "pageSize")]
    [InlineData("page=0", "page")]
    [InlineData("sort=cheapest", "sort")]
    public async Task An_impossible_page_request_is_refused_and_names_the_field(string query, string field)
    {
        SeedFiveProjects();

        var answer = await _client.GetAsync($"/api/v1/projects?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);

        using var problem = await JsonAsync(answer);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
    }

    /// <summary>Protects the filters: a category matches regardless of case, and a search term matches title or summary.</summary>
    [Fact]
    public async Task Filtering_and_searching_narrow_the_list()
    {
        SeedFiveProjects();

        using var byCategory = await JsonAsync(await _client.GetAsync("/api/v1/projects?category=WEB"));
        Assert.Equal(5, byCategory.RootElement.GetProperty("total").GetInt32());

        using var byTerm = await JsonAsync(await _client.GetAsync("/api/v1/projects?q=dashboard"));
        Assert.Equal(1, byTerm.RootElement.GetProperty("total").GetInt32());
        Assert.Equal("nova-dash", byTerm.RootElement.GetProperty("items")[0].GetProperty("slug").GetString());
    }

    /// <summary>
    /// Protects the deployed site: the unversioned route it calls still answers with a bare array,
    /// not the paginated envelope, so shipping the versioned surface cannot break the live page.
    /// </summary>
    [Fact]
    public async Task The_unversioned_project_route_keeps_its_original_shape()
    {
        SeedFiveProjects();

        var answer = await _client.GetAsync("/api/projects");

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var body = await JsonAsync(answer);
        Assert.Equal(JsonValueKind.Array, body.RootElement.ValueKind);
        Assert.Equal(5, body.RootElement.GetArrayLength());
    }

    /// <summary>Protects the version boundary: a version this API does not serve is refused rather than answered by v1.</summary>
    [Fact]
    public async Task An_unknown_api_version_is_refused()
    {
        var answer = await _client.GetAsync("/api/v2/projects");

        Assert.False(answer.IsSuccessStatusCode);
        Assert.True((int)answer.StatusCode is >= 400 and < 500, $"got {(int)answer.StatusCode}");
    }

    /// <summary>Protects the error contract: a missing resource is a problem document that names what was missing.</summary>
    [Fact]
    public async Task A_missing_project_is_a_problem_document()
    {
        var answer = await _client.GetAsync("/api/v1/projects/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        Assert.Equal("application/problem+json", answer.Content.Headers.ContentType?.MediaType);

        using var problem = await JsonAsync(answer);
        Assert.Equal("does-not-exist", problem.RootElement.GetProperty("slug").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
    }

    /// <summary>
    /// Protects the log's join key: every answer carries an id, a caller's id is echoed back, and an
    /// id that could forge a log line is replaced rather than trusted.
    /// </summary>
    [Fact]
    public async Task Every_answer_carries_a_request_id_and_a_bad_one_is_replaced()
    {
        var generated = await _client.GetAsync("/");
        var id = Assert.Single(generated.Headers.GetValues("X-Request-Id"));
        Assert.False(string.IsNullOrWhiteSpace(id));

        using var withHeader = new HttpRequestMessage(HttpMethod.Get, "/");
        withHeader.Headers.Add("X-Request-Id", "abc-123");
        var echoed = await _client.SendAsync(withHeader);
        Assert.Equal("abc-123", Assert.Single(echoed.Headers.GetValues("X-Request-Id")));

        using var hostile = new HttpRequestMessage(HttpMethod.Get, "/");
        hostile.Headers.Add("X-Request-Id", "line one line two");
        var replaced = await _client.SendAsync(hostile);
        var replacement = Assert.Single(replaced.Headers.GetValues("X-Request-Id"));
        Assert.NotEqual("line one line two", replacement);
        Assert.Equal(32, replacement.Length);
    }

    /// <summary>Protects the guessing budget: the sign-in routes stop answering after ten attempts from one caller.</summary>
    [Fact]
    public async Task The_sign_in_routes_are_rate_limited()
    {
        HttpResponseMessage? refused = null;

        for (var attempt = 1; attempt <= 11; attempt++)
        {
            var answer = await _client.PostAsJsonAsync("/api/v1/auth/register",
                new { email = $"person{attempt}@example.com", password = ApiFactory.GoodPassword });

            if (answer.StatusCode == HttpStatusCode.TooManyRequests)
            {
                refused = answer;
                break;
            }
        }

        Assert.NotNull(refused);
        Assert.NotNull(refused!.Headers.RetryAfter);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>Protects liveness: it answers without consulting the database, so a sleeping database cannot restart the container.</summary>
    [Fact]
    public async Task Liveness_answers_without_a_database()
    {
        var answer = await _client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("Healthy", await answer.Content.ReadAsStringAsync());
    }

    /// <summary>Protects readiness: it names each dependency it checked, so a 503 says which one failed.</summary>
    [Fact]
    public async Task Readiness_names_the_dependencies_it_checked()
    {
        var answer = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var body = await JsonAsync(answer);
        Assert.Equal("ready", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("up", body.RootElement.GetProperty("database").GetString());
        Assert.Contains(body.RootElement.GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("name").GetString() == "database");
    }

    /// <summary>
    /// Protects the deploy question: after a push, "which build is live" is answered by the service
    /// itself rather than by inference from a redeploy that may or may not have happened.
    /// </summary>
    [Fact]
    public async Task The_version_endpoint_names_the_running_build()
    {
        var answer = await _client.GetAsync("/api/v1/version");

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var body = await JsonAsync(answer);
        Assert.Equal("portfolio-api", body.RootElement.GetProperty("service").GetString());
        Assert.StartsWith("2.0.0", body.RootElement.GetProperty("version").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("commit").GetString()));
    }

    private void SeedFiveProjects()
    {
        var db = _factory.OpenDatabase();

        for (var index = 1; index <= 5; index++)
        {
            db.Projects.Add(new Project
            {
                Slug = index == 1 ? "nova-dash" : $"project-{index}",
                Title = index == 1 ? "NovaDash" : $"Project {index}",
                Summary = index == 1 ? "An analytics dashboard." : "A project.",
                Description = "Built for the tests.",
                Category = "web",
                SortOrder = index
            });
        }

        db.SaveChanges();
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
