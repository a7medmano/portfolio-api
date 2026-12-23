using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace PortfolioApi.Tests;

/// <summary>
/// The contact endpoint, which is the only thing on this API a stranger can write to. Each test
/// names the failure it would catch: a 201 with no row, a row whose fields are not what was sent, a
/// validation rule that only the browser enforces, a bot that fills the hidden field and still gets
/// stored, a budget that lets a script keep writing, and an admin route that answers without the key.
/// </summary>
public sealed class ContactTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    /// <summary>Starts a host with its own empty database.</summary>
    public ContactTests() => _client = _factory.CreateClient();

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>Protects the form's whole purpose: the message lands, with the fields that were sent.</summary>
    [Fact]
    public async Task A_message_is_stored_with_the_fields_that_were_sent()
    {
        var answer = await _client.PostAsJsonAsync("/api/contact", new
        {
            name = "  Test Person  ",
            email = "Person@Example.com",
            subject = "  A project  ",
            message = "  I would like to talk about a backend.  "
        });

        Assert.Equal(HttpStatusCode.Created, answer.StatusCode);

        var db = _factory.OpenDatabase();
        var stored = await db.ContactMessages.SingleAsync();

        Assert.Equal("Test Person", stored.Name);
        Assert.Equal("person@example.com", stored.Email);
        Assert.Equal("email", stored.ContactKind);
        Assert.Equal("A project", stored.Subject);
        Assert.Equal("I would like to talk about a backend.", stored.Message);
        Assert.Equal("portfolio", stored.Source);
        Assert.False(stored.IsRead);
    }

    /// <summary>
    /// Protects the one-field design: a phone number is accepted, stored in the form a phone can
    /// actually dial, and marked as a phone so the reply goes the right way.
    /// </summary>
    [Fact]
    public async Task A_local_mobile_number_is_stored_in_international_form()
    {
        var answer = await _client.PostAsJsonAsync("/api/contact", new
        {
            email = "01113098718",
            message = "Please call me about the API work."
        });

        Assert.Equal(HttpStatusCode.Created, answer.StatusCode);

        var db = _factory.OpenDatabase();
        var stored = await db.ContactMessages.SingleAsync();
        Assert.Equal("+201113098718", stored.Email);
        Assert.Equal("phone", stored.ContactKind);
    }

    /// <summary>
    /// Protects the validation that only exists on the server: a bad address is a 400 with a field
    /// error and nothing is written, so the table cannot fill with messages nobody can answer.
    /// </summary>
    [Theory]
    [InlineData("not-an-address")]
    [InlineData("no@tld")]
    [InlineData("two@@example.com")]
    [InlineData("00000000000")]
    [InlineData("0113098718")]
    public async Task A_contact_that_could_never_be_answered_is_refused_and_stores_nothing(string contact)
    {
        var answer = await _client.PostAsJsonAsync("/api/contact", new
        {
            email = contact,
            message = "A message long enough to pass the length rule."
        });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("email", out _),
            "The refusal did not name the field that was wrong.");

        var db = _factory.OpenDatabase();
        Assert.Equal(0, await db.ContactMessages.CountAsync());
    }

    /// <summary>Protects the message rules, which are the ones a real visitor can trip by accident.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("short")]
    public async Task A_message_that_is_too_short_is_refused(string message)
    {
        var answer = await _client.PostAsJsonAsync("/api/contact", new
        {
            email = "person@example.com",
            message
        });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        var db = _factory.OpenDatabase();
        Assert.Equal(0, await db.ContactMessages.CountAsync());
    }

    /// <summary>
    /// Protects the honeypot: a bot that fills the hidden field gets a 202 that looks like success
    /// and leaves no row. If this stored the message, every bot would have a free way in.
    /// </summary>
    [Fact]
    public async Task The_honeypot_answers_accepted_and_stores_nothing()
    {
        var answer = await _client.PostAsJsonAsync("/api/contact", new
        {
            email = "bot@example.com",
            message = "Buy cheap things at my website, click here now.",
            website = "http://spam.example"
        });

        Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);
        var db = _factory.OpenDatabase();
        Assert.Equal(0, await db.ContactMessages.CountAsync());
    }

    /// <summary>
    /// Protects the per-caller budget: five accepted messages per ten minutes, the sixth refused with
    /// a 429 and a Retry-After, and the table still holding five rows. Counting the rows is the point
    /// of the test; the status code alone would pass if the sixth were stored and then refused.
    /// </summary>
    [Fact]
    public async Task The_sixth_accepted_message_in_the_window_is_refused_and_stores_five()
    {
        for (var i = 0; i < 5; i++)
        {
            var created = await _client.PostAsJsonAsync("/api/contact", new
            {
                email = $"person{i}@example.com",
                message = $"Message number {i}, long enough to be accepted."
            });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        var refused = await _client.PostAsJsonAsync("/api/contact", new
        {
            email = "sixth@example.com",
            message = "One more message, which the budget should refuse."
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.True(refused.Headers.Contains("Retry-After"), "The refusal did not say when to come back.");

        var db = _factory.OpenDatabase();
        Assert.Equal(5, await db.ContactMessages.CountAsync());
        Assert.False(await db.ContactMessages.AnyAsync(m => m.Email == "sixth@example.com"));
    }

    /// <summary>
    /// Protects the route limiter, which counts attempts rather than accepted messages: a script
    /// that keeps sending invalid bodies is stopped too, because probing costs a permit. Thirty
    /// attempts pass, the thirty-first is refused.
    /// </summary>
    [Fact]
    public async Task The_thirty_first_attempt_from_one_caller_is_refused()
    {
        for (var i = 0; i < 30; i++)
        {
            var attempt = await _client.PostAsJsonAsync("/api/contact", new
            {
                email = "not-an-address",
                message = "A message long enough to pass the length rule."
            });
            Assert.Equal(HttpStatusCode.BadRequest, attempt.StatusCode);
        }

        var refused = await _client.PostAsJsonAsync("/api/contact", new
        {
            email = "not-an-address",
            message = "A message long enough to pass the length rule."
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.True(refused.Headers.Contains("Retry-After"), "The refusal did not say when to come back.");
    }

    /// <summary>
    /// Protects the messages route: without the admin key it is a 401, not a list of everything
    /// strangers have written to the site.
    /// </summary>
    [Fact]
    public async Task Reading_the_messages_without_the_key_is_a_401()
    {
        var answer = await _client.GetAsync("/api/contact/messages");
        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
    }

    /// <summary>Protects the inbox the owner actually reads, and the unread filter it offers.</summary>
    [Fact]
    public async Task With_the_key_the_messages_are_listed_and_the_unread_filter_works()
    {
        await _client.PostAsJsonAsync("/api/contact", new
        {
            name = "Someone",
            email = "someone@example.com",
            subject = "Hello",
            message = "A message that should appear in the list."
        });

        var all = await GetWithKeyAsync("/api/contact/messages");
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        using (var doc = JsonDocument.Parse(await all.Content.ReadAsStringAsync()))
        {
            Assert.Equal(1, doc.RootElement.GetProperty("count").GetInt32());
            var message = doc.RootElement.GetProperty("messages")[0];
            Assert.Equal("someone@example.com", message.GetProperty("email").GetString());
            Assert.False(message.GetProperty("isRead").GetBoolean());
        }

        var unread = await GetWithKeyAsync("/api/contact/messages?unreadOnly=true");
        using (var doc = JsonDocument.Parse(await unread.Content.ReadAsStringAsync()))
            Assert.Equal(1, doc.RootElement.GetProperty("count").GetInt32());
    }

    /// <summary>
    /// Protects the read/unread state: marking a message read flips the row, and marking one that
    /// does not exist is a 404 rather than a silent success.
    /// </summary>
    [Fact]
    public async Task Marking_a_message_read_flips_it_and_an_unknown_id_is_404()
    {
        await _client.PostAsJsonAsync("/api/contact", new
        {
            email = "reader@example.com",
            message = "A message that will be marked as read."
        });

        var db = _factory.OpenDatabase();
        var id = (await db.ContactMessages.SingleAsync()).Id;

        var marked = await PostWithKeyAsync($"/api/contact/messages/{id}/read");
        Assert.Equal(HttpStatusCode.OK, marked.StatusCode);

        // The row was read once above, so this context is still tracking the unread copy. Asking the
        // database again means clearing that, otherwise the assertion reads its own cache.
        db.ChangeTracker.Clear();
        Assert.True((await db.ContactMessages.SingleAsync()).IsRead);

        var missing = await PostWithKeyAsync($"/api/contact/messages/{Guid.NewGuid()}/read");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    /// <summary>
    /// Protects the reply the site shows: the visitor gets a body naming what was stored, and no
    /// Location header pointing at a route that needs an admin key.
    /// </summary>
    [Fact]
    public async Task The_created_answer_names_the_contact_kind_and_offers_no_location()
    {
        var answer = await _client.PostAsJsonAsync("/api/contact", new
        {
            email = "kind@example.com",
            message = "A message whose answer should name the contact kind."
        });

        Assert.Equal(HttpStatusCode.Created, answer.StatusCode);
        Assert.Null(answer.Headers.Location);

        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal("email", doc.RootElement.GetProperty("contactKind").GetString());
        Assert.NotEqual(Guid.Empty, doc.RootElement.GetProperty("id").GetGuid());
    }

    private Task<HttpResponseMessage> GetWithKeyAsync(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Admin-Key", ApiFactory.AdminKey);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> PostWithKeyAsync(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("X-Admin-Key", ApiFactory.AdminKey);
        return _client.SendAsync(request);
    }
}
