using System.Net;
using System.Text.Json;
using Xunit;

namespace PortfolioApi.Tests;

/// <summary>
/// The endpoints the site reads its whole page from. Each test names the failure it would catch: a
/// payload that drops a field the page renders, a filter that ignores what it was given, a slug
/// lookup that answers 200 to a slug nobody has.
///
/// The rows come from <see cref="ApiFactory.SeedContent"/>, so every assertion can name an exact
/// value instead of "there is something".
/// </summary>
public sealed class ContentTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    /// <summary>Seeds the fixed content and starts the host.</summary>
    public ContentTests()
    {
        _client = _factory.CreateClient();
        _factory.SeedContent();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>Protects the one call the site makes for everything: projects, services, skills.</summary>
    [Fact]
    public async Task Content_carries_projects_services_and_skills_grouped()
    {
        var answer = await _client.GetAsync("/api/content");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        var projects = root.GetProperty("projects");
        Assert.Equal(2, projects.GetArrayLength());
        Assert.Equal("gameverse", projects[0].GetProperty("slug").GetString());

        var services = root.GetProperty("services");
        Assert.Equal(1, services.GetArrayLength());
        Assert.Equal("backend", services[0].GetProperty("slug").GetString());

        var skills = root.GetProperty("skills");
        Assert.Equal(2, skills.GetArrayLength());
        Assert.Equal("Languages", skills[0].GetProperty("category").GetString());
        Assert.Equal("C#", skills[0].GetProperty("items")[0].GetProperty("name").GetString());
    }

    /// <summary>
    /// Protects the bilingual fields the page renders next to the English ones: the Arabic summary,
    /// the alt text and the feature lists have to survive the round trip as arrays, not as a
    /// comma-joined string.
    /// </summary>
    [Fact]
    public async Task A_project_keeps_its_arabic_fields_and_its_arrays()
    {
        var answer = await _client.GetAsync("/api/projects/gameverse");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var project = doc.RootElement;

        Assert.Equal("متجر ألعاب.", project.GetProperty("summaryAr").GetString());
        Assert.Equal("web", project.GetProperty("category").GetString());
        Assert.Equal(JsonValueKind.Array, project.GetProperty("techStack").ValueKind);
        Assert.Equal(2, project.GetProperty("techStack").GetArrayLength());
        Assert.Equal("سلة", project.GetProperty("featuresAr")[0].GetString());
        Assert.True(project.GetProperty("featured").GetBoolean());
    }

    /// <summary>Protects the order the page lays projects out in.</summary>
    [Fact]
    public async Task Projects_come_back_in_their_sort_order()
    {
        var answer = await _client.GetAsync("/api/projects");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var slugs = doc.RootElement.EnumerateArray()
            .Select(p => p.GetProperty("slug").GetString()).ToArray();

        Assert.Equal(new[] { "gameverse", "weather-app" }, slugs);
    }

    /// <summary>Protects the featured filter: the home page shows the featured set, and only that.</summary>
    [Fact]
    public async Task Featured_projects_are_the_only_ones_returned()
    {
        var answer = await _client.GetAsync("/api/projects?featured=true");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var slugs = doc.RootElement.EnumerateArray()
            .Select(p => p.GetProperty("slug").GetString()).ToArray();

        Assert.Equal(new[] { "gameverse" }, slugs);
    }

    /// <summary>
    /// Protects the not-found path: a slug nobody has is a 404 with a body that says which slug,
    /// not a 200 with an empty object and not a 500.
    /// </summary>
    [Fact]
    public async Task An_unknown_slug_is_404_and_names_the_slug()
    {
        var answer = await _client.GetAsync("/api/projects/no-such-project");
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal("project_not_found", doc.RootElement.GetProperty("error").GetString());
        Assert.Equal("no-such-project", doc.RootElement.GetProperty("slug").GetString());
    }

    /// <summary>Protects the grouped skills view the site's tag cloud reads.</summary>
    [Fact]
    public async Task Skills_grouped_by_category_keep_one_entry_per_category()
    {
        var answer = await _client.GetAsync("/api/skills?grouped=true");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var groups = doc.RootElement.EnumerateArray().ToArray();

        Assert.Equal(2, groups.Length);
        Assert.Equal("Languages", groups[0].GetProperty("category").GetString());
        Assert.Equal("Frameworks", groups[1].GetProperty("category").GetString());
    }

    /// <summary>Protects the flat skills list, which the filter buttons use.</summary>
    [Fact]
    public async Task Skills_flat_list_names_the_category_of_each_one()
    {
        var answer = await _client.GetAsync("/api/skills");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var skills = doc.RootElement.EnumerateArray().ToArray();

        Assert.Equal(2, skills.Length);
        Assert.Equal("Angular", skills[1].GetProperty("name").GetString());
        Assert.Equal("Frameworks", skills[1].GetProperty("category").GetString());
    }

    /// <summary>Protects the services list, including the bullets the card renders.</summary>
    [Fact]
    public async Task Services_carry_their_bullets_as_an_array()
    {
        var answer = await _client.GetAsync("/api/services");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        var service = doc.RootElement[0];

        Assert.Equal("Backend", service.GetProperty("title").GetString());
        Assert.Equal(2, service.GetProperty("bullets").GetArrayLength());
    }

    /// <summary>
    /// Protects the browser's preflight: the site's origin is allowed and a stranger's is not. A
    /// policy that allowed everything would pass the first half of this and fail the second.
    /// </summary>
    [Fact]
    public async Task Cors_allows_the_site_and_refuses_a_stranger()
    {
        var allowed = new HttpRequestMessage(HttpMethod.Get, "/api/projects");
        allowed.Headers.Add("Origin", "https://ahmedali.is-a.dev");
        var allowedAnswer = await _client.SendAsync(allowed);
        Assert.True(allowedAnswer.Headers.Contains("Access-Control-Allow-Origin"),
            "The site's own origin was not allowed.");

        var stranger = new HttpRequestMessage(HttpMethod.Get, "/api/projects");
        stranger.Headers.Add("Origin", "https://evil.example");
        var strangerAnswer = await _client.SendAsync(stranger);
        Assert.False(strangerAnswer.Headers.Contains("Access-Control-Allow-Origin"),
            "An unknown origin was allowed.");
    }
}
