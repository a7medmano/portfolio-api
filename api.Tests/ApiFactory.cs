using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortfolioApi.Auth;
using PortfolioApi.Data;
using PortfolioApi.Models;

namespace PortfolioApi.Tests;

/// <summary>
/// Hosts the real API in process against an in-memory database. One factory is one database, so a
/// row a test wrote can never be the reason another test passes.
///
/// The startup tasks are skipped: they run Postgres migrations, and there is no Postgres here. The
/// rows a test needs are seeded by the test itself, which also makes the expectation readable in
/// the test instead of hidden in a seeder.
///
/// The two things that would otherwise leave the process are replaced: email is captured in
/// <see cref="Email"/>, and Google token verification is answered by <see cref="Google"/>.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>The admin key the host is given, so a test can prove both the refusal and the read.</summary>
    public const string AdminKey = "test-admin-key-not-a-real-one";

    /// <summary>The signing key every test host uses. Long enough to satisfy the real validator.</summary>
    public const string SigningKey = "test-signing-key-that-is-long-enough-0123456789";

    /// <summary>The address that is made an administrator on this host.</summary>
    public const string AdminEmail = "admin@example.com";

    /// <summary>A password that satisfies the policy, so a test that is not about passwords passes.</summary>
    public const string GoodPassword = "Correct1horse";

    /// <summary>The Google client id this host accepts.</summary>
    public const string GoogleClientId = "test-google-client-id.apps.googleusercontent.com";

    /// <summary>
    /// Never dialled: the database is replaced below. Program still resolves a connection string
    /// while it builds, so it has to be present and well formed.
    /// </summary>
    protected const string PlaceholderConnection =
        "Host=127.0.0.1;Port=5432;Database=unused;Username=unused;Password=unused";

    private readonly string _databaseName = $"portfolio-tests-{Guid.NewGuid():N}";

    /// <summary>Every message the API tried to send, in order.</summary>
    public CapturingEmailSender Email { get; } = new();

    /// <summary>The Google verifier the host uses instead of calling Google.</summary>
    public FakeGoogleTokenValidator Google { get; } = new();

    /// <summary>Sets what the API reads from the environment before the host is built.</summary>
    public ApiFactory()
    {
        Environment.SetEnvironmentVariable("DATABASE_URL", null);
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", PlaceholderConnection);
        Environment.SetEnvironmentVariable("CONTACT_ADMIN_KEY", AdminKey);
        Environment.SetEnvironmentVariable("CORS_ORIGINS", null);
        Environment.SetEnvironmentVariable("JWT_SIGNING_KEY", SigningKey);
        Environment.SetEnvironmentVariable("ADMIN_EMAILS", AdminEmail);
        Environment.SetEnvironmentVariable("GOOGLE_CLIENT_IDS", GoogleClientId);
        Environment.SetEnvironmentVariable("EMAIL_SMTP_HOST", null);
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(_databaseName));

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Email);

            services.RemoveAll<IGoogleTokenValidator>();
            services.AddSingleton<IGoogleTokenValidator>(Google);
        });
    }

    /// <summary>
    /// The rows the content tests read: two projects (one featured), one service, two skills in
    /// different categories. Deliberately small and fixed, so an assertion can name an exact value.
    /// </summary>
    public void SeedContent()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.Projects.AddRange(
            new Project
            {
                Slug = "gameverse",
                Title = "GameVerse",
                Summary = "A games store.",
                Description = "A store with a cart.",
                Category = "web",
                TechStack = new[] { "C#", "Angular" },
                FeaturesEn = new[] { "Cart", "Checkout" },
                FeaturesAr = new[] { "سلة", "دفع" },
                SummaryAr = "متجر ألعاب.",
                Featured = true,
                Year = 2025,
                SortOrder = 1
            },
            new Project
            {
                Slug = "weather-app",
                Title = "Weather",
                Summary = "A three-day forecast.",
                Description = "Cached forecasts.",
                Category = "web",
                TechStack = new[] { "C#" },
                Featured = false,
                Year = 2025,
                SortOrder = 2
            });

        db.Services.Add(new Service
        {
            Slug = "backend",
            Title = "Backend",
            Description = "APIs that hold up.",
            Icon = "server",
            Bullets = new[] { "C#", "Postgres" },
            SortOrder = 1
        });

        db.Skills.AddRange(
            new Skill { Name = "C#", Category = "Languages", SortOrder = 1 },
            new Skill { Name = "Angular", Category = "Frameworks", SortOrder = 2 });

        db.SaveChanges();
    }

    /// <summary>
    /// Reads through the same database the host writes to, for assertions about rows. The scope is
    /// left open on purpose: disposing it would dispose the context the caller is about to read.
    /// </summary>
    public AppDbContext OpenDatabase()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    /// <summary>
    /// Registers an account, reads the code out of the captured email, confirms it, and returns the
    /// session. This is the path a person walks, not a shortcut around it.
    /// </summary>
    public async Task<Session> RegisterAndConfirmAsync(HttpClient client, string email, string password = GoodPassword)
    {
        var registered = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password });
        registered.EnsureSuccessStatusCode();

        var code = Email.LastCodeFor(email);
        var verified = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, code });

        return await ReadSessionAsync(verified);
    }

    /// <summary>Signs in with a password and returns the session the API handed out.</summary>
    public static async Task<Session> SignInAsync(HttpClient client, string email, string password = GoodPassword)
    {
        var answer = await client.PostAsJsonAsync("/api/v1/auth/sign-in", new { email, password });
        return await ReadSessionAsync(answer);
    }

    private static async Task<Session> ReadSessionAsync(HttpResponseMessage answer)
    {
        var body = await answer.Content.ReadAsStringAsync();

        if (!answer.IsSuccessStatusCode)
            throw new InvalidOperationException($"Expected a session, got {(int)answer.StatusCode}: {body}");

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var root = document.RootElement;

        return new Session(
            root.GetProperty("accessToken").GetString()!,
            root.GetProperty("refreshToken").GetString()!);
    }
}

/// <summary>A pair of tokens, as the API hands them out.</summary>
public sealed record Session(string AccessToken, string RefreshToken);

/// <summary>Keeps every message the API tried to send so a test can read the code out of it.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private static readonly Regex SixDigits = new(@"\b(\d{6})\b", RegexOptions.Compiled);

    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    /// <summary>Everything sent so far, oldest first.</summary>
    public IReadOnlyList<EmailMessage> Sent => _sent.ToArray();

    /// <inheritdoc />
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    /// <summary>The six-digit code in the last message sent to an address.</summary>
    public string LastCodeFor(string address)
    {
        var message = _sent.LastOrDefault(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase))
                      ?? throw new InvalidOperationException($"No email was sent to {address}.");

        var match = SixDigits.Match(message.TextBody);

        return match.Success
            ? match.Groups[1].Value
            : throw new InvalidOperationException($"The message to {address} carried no six-digit code.");
    }

    /// <summary>How many messages went to an address.</summary>
    public int CountFor(string address) =>
        _sent.Count(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Answers Google token verification without the network. A test sets the identity it wants
/// returned and the token that unlocks it, so the endpoint's own logic is what gets exercised.
/// </summary>
public sealed class FakeGoogleTokenValidator : IGoogleTokenValidator
{
    /// <summary>The token the fake accepts.</summary>
    public const string AcceptedToken = "valid-google-token";

    /// <summary>What a valid token resolves to.</summary>
    public GoogleIdentity Identity { get; set; } = new("google-subject-1", "google@example.com", true, "Google Person");

    /// <inheritdoc />
    public Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken) =>
        Task.FromResult(idToken == AcceptedToken ? Identity : null);
}
