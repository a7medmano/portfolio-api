using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PortfolioApi.Auth;
using Xunit;

namespace PortfolioApi.Tests;

/// <summary>
/// The account lifecycle end to end, over the real host: register, read the emailed code, confirm,
/// sign in, rotate, recover. Each test names the failure it would catch, and each one fails if the
/// rule it is about is removed from the implementation.
/// </summary>
public sealed class AuthTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    /// <summary>Starts a host with its own empty database and its own captured outbox.</summary>
    public AuthTests() => _client = _factory.CreateClient();

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /// <summary>Protects the first half of registration: a code is mailed, and no session is handed out yet.</summary>
    [Fact]
    public async Task Registration_sends_a_code_and_hands_out_no_session()
    {
        var answer = await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "sara@example.com", password = ApiFactory.GoodPassword });

        Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);

        var body = await answer.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body);

        var sent = Assert.Single(_factory.Email.Sent);
        Assert.Equal("sara@example.com", sent.To);
        Assert.Matches(@"\b\d{6}\b", sent.TextBody);

        var stored = await _factory.OpenDatabase().UserAccounts.SingleAsync();
        Assert.Null(stored.EmailConfirmedAt);
        Assert.DoesNotContain(ApiFactory.GoodPassword, stored.PasswordHash!);
    }

    /// <summary>
    /// Protects the non-enumeration rule: asking to register an address that already has an account
    /// gets the same answer as a fresh one, and no second message is sent to that inbox.
    /// </summary>
    [Fact]
    public async Task Registering_an_address_that_already_has_an_account_says_the_same_thing()
    {
        await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");
        var sentBefore = _factory.Email.CountFor("sara@example.com");

        var again = await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "sara@example.com", password = "Another1horse" });

        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        Assert.Equal(sentBefore, _factory.Email.CountFor("sara@example.com"));
        Assert.Equal(1, await _factory.OpenDatabase().UserAccounts.CountAsync());
    }

    /// <summary>Protects the code check: a wrong code confirms nothing, and the address still cannot sign in.</summary>
    [Fact]
    public async Task A_wrong_code_leaves_the_address_unconfirmed_and_refuses_sign_in()
    {
        await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "sara@example.com", password = ApiFactory.GoodPassword });

        var wrong = await _client.PostAsJsonAsync("/api/v1/auth/verify-email",
            new { email = "sara@example.com", code = "000000" });

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using var problem = await JsonAsync(wrong);
        Assert.Equal("invalid_code", problem.RootElement.GetProperty("code").GetString());

        var stored = await _factory.OpenDatabase().UserAccounts.SingleAsync();
        Assert.Null(stored.EmailConfirmedAt);

        var signIn = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "sara@example.com", password = ApiFactory.GoodPassword });

        Assert.Equal(HttpStatusCode.Forbidden, signIn.StatusCode);
        using var refused = await JsonAsync(signIn);
        Assert.Equal("email_not_verified", refused.RootElement.GetProperty("code").GetString());
    }

    /// <summary>Protects the whole happy path: the right code confirms the address and returns a usable session.</summary>
    [Fact]
    public async Task The_right_code_confirms_the_address_and_signs_the_person_in()
    {
        var session = await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        Assert.False(string.IsNullOrWhiteSpace(session.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(session.RefreshToken));

        var me = await GetWithTokenAsync("/api/v1/auth/me", session.AccessToken);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var profile = await JsonAsync(me);
        Assert.Equal("sara@example.com", profile.RootElement.GetProperty("email").GetString());
        Assert.True(profile.RootElement.GetProperty("emailConfirmed").GetBoolean());
    }

    /// <summary>
    /// Protects the answer a stranger sees: a wrong password and an address that has no account are
    /// indistinguishable, so the endpoint cannot be used to test which addresses are registered.
    /// </summary>
    [Fact]
    public async Task A_wrong_password_and_an_unknown_address_get_the_same_answer()
    {
        await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        var wrongPassword = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "sara@example.com", password = "Wrong1horse" });
        var unknownAddress = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "nobody@example.com", password = ApiFactory.GoodPassword });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownAddress.StatusCode);

        using var first = await JsonAsync(wrongPassword);
        using var second = await JsonAsync(unknownAddress);

        Assert.Equal(first.RootElement.GetProperty("title").GetString(), second.RootElement.GetProperty("title").GetString());
        Assert.Equal(first.RootElement.GetProperty("detail").GetString(), second.RootElement.GetProperty("detail").GetString());
        Assert.Equal("invalid_credentials", first.RootElement.GetProperty("code").GetString());
    }

    /// <summary>
    /// Protects the lockout: after five failed attempts the account refuses the right password too,
    /// and says how long to wait instead of inviting another guess.
    /// </summary>
    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_against_the_right_one()
    {
        await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var failed = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
                new { email = "sara@example.com", password = "Wrong1horse" });
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        var fifth = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "sara@example.com", password = "Wrong1horse" });
        Assert.Equal(HttpStatusCode.Locked, fifth.StatusCode);
        Assert.NotNull(fifth.Headers.RetryAfter);

        var correct = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "sara@example.com", password = ApiFactory.GoodPassword });
        Assert.Equal(HttpStatusCode.Locked, correct.StatusCode);
    }

    /// <summary>Protects rotation: the token that was just spent cannot be spent again.</summary>
    [Fact]
    public async Task A_refresh_token_works_once()
    {
        var session = await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        var rotated = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);

        using var fresh = await JsonAsync(rotated);
        var newToken = fresh.RootElement.GetProperty("refreshToken").GetString();
        Assert.NotEqual(session.RefreshToken, newToken);

        var replay = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    /// <summary>
    /// Protects the reason rotation exists: a token that comes back twice means it leaked, so the
    /// whole family is revoked, including the replacement the thief never saw.
    /// </summary>
    [Fact]
    public async Task Reusing_a_spent_refresh_token_kills_the_replacement_too()
    {
        var session = await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        var rotated = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        using var fresh = await JsonAsync(rotated);
        var replacement = fresh.RootElement.GetProperty("refreshToken").GetString();

        var replay = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        var afterDetection = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = replacement });
        Assert.Equal(HttpStatusCode.Unauthorized, afterDetection.StatusCode);

        // Both tokens are dead, and the record says why each one died: the first was rotated, the
        // second was taken down with its family. If the family revocation were removed, the
        // replacement would still be live here and this fails.
        var stored = await _factory.OpenDatabase().RefreshTokens.ToListAsync();
        Assert.All(stored, token => Assert.NotNull(token.RevokedAt));
        Assert.Contains(stored, token => token.RevokedReason == "reuse_detected");
        Assert.Contains(stored, token => token.RevokedReason == "rotated");
    }

    /// <summary>Protects sign-out: the token handed back is dead, not merely forgotten by the client.</summary>
    [Fact]
    public async Task Signing_out_revokes_the_refresh_token()
    {
        var session = await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        var signedOut = await _client.PostAsJsonAsync("/api/v1/auth/sign-out", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);

        var after = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    /// <summary>
    /// Protects the recovery path's teeth: a password reset ends every session the old password
    /// could have started, so a stolen refresh token dies with the password.
    /// </summary>
    [Fact]
    public async Task A_password_reset_ends_every_session_the_old_password_started()
    {
        var session = await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        await _client.PostAsJsonAsync("/api/v1/auth/password/forgot", new { email = "sara@example.com" });
        var code = _factory.Email.LastCodeFor("sara@example.com");

        var reset = await _client.PostAsJsonAsync("/api/v1/auth/password/reset",
            new { email = "sara@example.com", code, newPassword = "Different2horse" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        var oldToken = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, oldToken.StatusCode);

        var oldPassword = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "sara@example.com", password = ApiFactory.GoodPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);

        var newPassword = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "sara@example.com", password = "Different2horse" });
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
    }

    /// <summary>Protects the reset's other half: without the emailed code, nothing changes.</summary>
    [Fact]
    public async Task A_reset_without_the_emailed_code_changes_nothing()
    {
        await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");

        var reset = await _client.PostAsJsonAsync("/api/v1/auth/password/reset",
            new { email = "sara@example.com", code = "123456", newPassword = "Different2horse" });

        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
        using var problem = await JsonAsync(reset);
        Assert.Equal("invalid_code", problem.RootElement.GetProperty("code").GetString());

        var stillWorks = await _client.PostAsJsonAsync("/api/v1/auth/sign-in",
            new { email = "sara@example.com", password = ApiFactory.GoodPassword });
        Assert.Equal(HttpStatusCode.OK, stillWorks.StatusCode);
    }

    /// <summary>
    /// Protects the six-digit space: five wrong guesses burn the code, so the code cannot be walked
    /// through by a script even inside its ten-minute life.
    /// </summary>
    [Fact]
    public async Task The_emailed_code_dies_after_five_wrong_guesses()
    {
        await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "sara@example.com", password = ApiFactory.GoodPassword });
        var code = _factory.Email.LastCodeFor("sara@example.com");

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var wrong = await _client.PostAsJsonAsync("/api/v1/auth/verify-email",
                new { email = "sara@example.com", code = "000000" });
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        var burnt = await _client.PostAsJsonAsync("/api/v1/auth/verify-email",
            new { email = "sara@example.com", code });

        Assert.Equal(HttpStatusCode.BadRequest, burnt.StatusCode);
        using var problem = await JsonAsync(burnt);
        Assert.Equal("code_burnt", problem.RootElement.GetProperty("code").GetString());
    }

    /// <summary>
    /// Protects the authorization rule: an account that is signed in but is not the owner and is not
    /// an administrator gets 403, while the owner and an administrator both get the record.
    /// </summary>
    [Fact]
    public async Task Another_persons_account_is_forbidden_not_hidden()
    {
        var sara = await _factory.RegisterAndConfirmAsync(_client, "sara@example.com");
        var omar = await _factory.RegisterAndConfirmAsync(_client, "omar@example.com");
        var admin = await _factory.RegisterAndConfirmAsync(_client, ApiFactory.AdminEmail);

        var saraId = await IdForAsync("sara@example.com");
        var omarId = await IdForAsync("omar@example.com");

        var ownRecord = await GetWithTokenAsync($"/api/v1/accounts/{saraId}", sara.AccessToken);
        Assert.Equal(HttpStatusCode.OK, ownRecord.StatusCode);

        var someoneElse = await GetWithTokenAsync($"/api/v1/accounts/{omarId}", sara.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, someoneElse.StatusCode);
        using var forbidden = await JsonAsync(someoneElse);
        Assert.Equal("not_your_account", forbidden.RootElement.GetProperty("code").GetString());

        var asAdmin = await GetWithTokenAsync($"/api/v1/accounts/{omarId}", admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, asAdmin.StatusCode);

        Assert.False(string.IsNullOrEmpty(omar.AccessToken));
    }

    /// <summary>Protects the error shape: an unauthenticated call is a problem document with a trace id, not an empty 401.</summary>
    [Fact]
    public async Task An_anonymous_request_to_me_is_a_problem_document()
    {
        var answer = await _client.GetAsync("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        Assert.Equal("application/problem+json", answer.Content.Headers.ContentType?.MediaType);

        using var problem = await JsonAsync(answer);
        Assert.Equal("Authentication required", problem.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
    }

    /// <summary>
    /// Protects signature validation: a token that is well formed and unexpired but signed with a
    /// different key is refused, which is what stops anyone minting their own session.
    /// </summary>
    [Fact]
    public async Task A_token_signed_with_another_key_is_refused()
    {
        var forged = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "portfolio-api",
            Audience = "portfolio-api-clients",
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes("an-entirely-different-signing-key-0123456789")),
                SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString(), ["role"] = "admin" }
        });

        var answer = await GetWithTokenAsync("/api/v1/auth/me", forged);

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
    }

    /// <summary>
    /// Protects the Google path: a verified Google identity creates one account and signs it in, and
    /// signing in again finds the same row instead of a twin.
    /// </summary>
    [Fact]
    public async Task Google_sign_in_creates_one_account_and_reuses_it()
    {
        var first = await _client.PostAsJsonAsync("/api/v1/auth/google",
            new { idToken = FakeGoogleTokenValidator.AcceptedToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var session = await JsonAsync(first);
        var accessToken = session.RootElement.GetProperty("accessToken").GetString()!;

        var me = await GetWithTokenAsync("/api/v1/auth/me", accessToken);
        using var profile = await JsonAsync(me);
        Assert.Equal("google@example.com", profile.RootElement.GetProperty("email").GetString());

        var second = await _client.PostAsJsonAsync("/api/v1/auth/google",
            new { idToken = FakeGoogleTokenValidator.AcceptedToken });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        Assert.Equal(1, await _factory.OpenDatabase().UserAccounts.CountAsync());
    }

    /// <summary>Protects the Google refusal: a token this API cannot verify buys nothing.</summary>
    [Fact]
    public async Task An_invalid_google_token_is_refused()
    {
        var answer = await _client.PostAsJsonAsync("/api/v1/auth/google", new { idToken = "not-a-google-token" });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        using var problem = await JsonAsync(answer);
        Assert.Equal("invalid_google_token", problem.RootElement.GetProperty("code").GetString());
    }

    /// <summary>Protects the input rules: a weak password and a malformed address are both named in one refusal.</summary>
    [Fact]
    public async Task Registration_refuses_a_weak_password_and_a_bad_address()
    {
        var answer = await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "not-an-address", password = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);

        using var problem = await JsonAsync(answer);
        var errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("email", out _));
        Assert.True(errors.TryGetProperty("password", out _));
    }

    private async Task<Guid> IdForAsync(string email)
    {
        var user = await _factory.OpenDatabase().UserAccounts.SingleAsync(u => u.Email == email);
        return user.Id;
    }

    private async Task<HttpResponseMessage> GetWithTokenAsync(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
