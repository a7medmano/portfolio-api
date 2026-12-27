using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using PortfolioApi.Models;

namespace PortfolioApi.Auth;

/// <summary>
/// Everything the auth stack reads from configuration, in one object so a test can hold a whole
/// policy in its hand instead of reaching into six environment variables.
/// </summary>
public sealed class AuthOptions
{
    /// <summary>The configuration section these values bind from.</summary>
    public const string SectionName = "Auth";

    /// <summary>The <c>iss</c> claim the API signs and requires.</summary>
    public string Issuer { get; set; } = "portfolio-api";

    /// <summary>The <c>aud</c> claim the API signs and requires.</summary>
    public string Audience { get; set; } = "portfolio-api-clients";

    /// <summary>The HMAC key, at least 32 bytes of entropy. Supplied by the environment, never by the repository.</summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>How long an access token lives. Short, because a refresh token is cheap to spend.</summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>How long a refresh token lives before the person has to sign in again.</summary>
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(14);

    /// <summary>How long an emailed six-digit code stays usable.</summary>
    public TimeSpan EmailCodeLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Wrong guesses allowed against one code before it is burnt.</summary>
    public int EmailCodeMaxAttempts { get; set; } = 5;

    /// <summary>Consecutive failed passwords that trigger a lockout.</summary>
    public int MaxFailedSignIns { get; set; } = 5;

    /// <summary>How long a locked account refuses password sign-in.</summary>
    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Addresses that are made administrators when their account is created.</summary>
    public string[] AdminEmails { get; set; } = Array.Empty<string>();

    /// <summary>Google OAuth client ids an ID token may have been issued to. Empty disables Google sign-in.</summary>
    public string[] GoogleClientIds { get; set; } = Array.Empty<string>();

    /// <summary>Whether an address is on the administrator list, compared case-insensitively.</summary>
    public bool IsAdmin(string email) =>
        AdminEmails.Any(admin => string.Equals(admin.Trim(), email, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Refuses a configuration the API cannot run safely on. Called once at startup so a missing
    /// signing key is a boot failure with a readable message, not a 500 on the first sign-in.
    /// </summary>
    public void Validate()
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(SigningKey))
            problems.Add("Auth:SigningKey (or JWT_SIGNING_KEY) is required.");
        else if (Encoding.UTF8.GetByteCount(SigningKey) < 32)
            problems.Add("Auth:SigningKey must be at least 32 bytes: a short key is a guessable key.");

        if (string.IsNullOrWhiteSpace(Issuer)) problems.Add("Auth:Issuer is required.");
        if (string.IsNullOrWhiteSpace(Audience)) problems.Add("Auth:Audience is required.");
        if (AccessTokenLifetime <= TimeSpan.Zero) problems.Add("Auth:AccessTokenLifetime must be positive.");
        if (RefreshTokenLifetime <= AccessTokenLifetime)
            problems.Add("Auth:RefreshTokenLifetime must be longer than the access token lifetime.");
        if (EmailCodeLifetime <= TimeSpan.Zero) problems.Add("Auth:EmailCodeLifetime must be positive.");
        if (EmailCodeMaxAttempts < 1) problems.Add("Auth:EmailCodeMaxAttempts must be at least 1.");
        if (MaxFailedSignIns < 1) problems.Add("Auth:MaxFailedSignIns must be at least 1.");
        if (LockoutDuration <= TimeSpan.Zero) problems.Add("Auth:LockoutDuration must be positive.");

        if (problems.Count > 0)
            throw new InvalidOperationException("Invalid auth configuration: " + string.Join(" ", problems));
    }
}

/// <summary>The password rules the API enforces, and the field errors a client sees when it breaks them.</summary>
public static class PasswordPolicy
{
    /// <summary>The shortest password the API accepts.</summary>
    public const int MinimumLength = 10;

    /// <summary>The longest password the API accepts, so a request cannot become a hash bomb.</summary>
    public const int MaximumLength = 128;

    /// <summary>Returns the field errors for a candidate password; empty means it is acceptable.</summary>
    public static Dictionary<string, string[]> Validate(string? password)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(password))
        {
            errors["password"] = new[] { "A password is required." };
            return errors;
        }

        if (password.Length < MinimumLength)
            errors["password"] = new[] { $"Password must be at least {MinimumLength} characters." };
        else if (password.Length > MaximumLength)
            errors["password"] = new[] { $"Password must be {MaximumLength} characters or fewer." };
        else if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            errors["password"] = new[] { "Password must contain at least one letter and one digit." };

        return errors;
    }
}

/// <summary>Hashes and checks passwords.</summary>
public interface IPasswordHasher
{
    /// <summary>Returns a self-describing hash that carries its algorithm, cost and salt.</summary>
    string Hash(string password);

    /// <summary>Checks a candidate against a stored hash in constant time.</summary>
    bool Verify(string hash, string password);

    /// <summary>Whether a stored hash was made with a weaker cost than the current policy.</summary>
    bool NeedsRehash(string hash);
}

/// <summary>
/// PBKDF2-HMAC-SHA256 with a per-password salt. The stored string names its own algorithm and cost,
/// so raising the iteration count later verifies old hashes and upgrades them on the next sign-in
/// instead of locking everyone out.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Algorithm = "pbkdf2-sha256";
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private static readonly HashAlgorithmName Prf = HashAlgorithmName.SHA256;

    /// <inheritdoc />
    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, Prf, KeySize);

        return string.Join('$',
            Algorithm,
            Iterations.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(key));
    }

    /// <inheritdoc />
    public bool Verify(string hash, string password)
    {
        if (!TryParse(hash, out var iterations, out var salt, out var expected))
            return false;

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, Prf, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <inheritdoc />
    public bool NeedsRehash(string hash) =>
        !TryParse(hash, out var iterations, out _, out _) || iterations < Iterations;

    private static bool TryParse(string hash, out int iterations, out byte[] salt, out byte[] key)
    {
        iterations = 0;
        salt = Array.Empty<byte>();
        key = Array.Empty<byte>();

        if (string.IsNullOrEmpty(hash))
            return false;

        var parts = hash.Split('$');
        if (parts.Length != 4 || parts[0] != Algorithm)
            return false;

        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out iterations) || iterations < 1)
            return false;

        try
        {
            salt = Convert.FromBase64String(parts[2]);
            key = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        return salt.Length > 0 && key.Length > 0;
    }
}

/// <summary>Writes the one error shape every refusal in this API uses.</summary>
public static class ProblemResponses
{
    /// <summary>
    /// Writes an RFC 9457 problem document. The trace id is included because the first question
    /// about any failure is "which request was that".
    /// </summary>
    public static Task WriteAsync(
        HttpContext context,
        int status,
        string title,
        string detail,
        IDictionary<string, object?>? extensions = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path,
            Type = $"https://httpstatuses.io/{status}"
        };

        problem.Extensions["traceId"] = context.TraceIdentifier;

        if (extensions is not null)
        {
            foreach (var (key, value) in extensions)
                problem.Extensions[key] = value;
        }

        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", context.RequestAborted);
    }
}

/// <summary>Wires the auth stack into the host.</summary>
public static class AuthSetup
{
    /// <summary>
    /// Reads the auth configuration, applies the flat environment overrides, refuses an unusable
    /// one, and registers authentication, authorization and the password hasher.
    /// </summary>
    public static AuthOptions AddPortfolioAuth(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>() ?? new AuthOptions();

        options.SigningKey = Environment.GetEnvironmentVariable("JWT_SIGNING_KEY") ?? options.SigningKey;
        options.AdminEmails = Split(Environment.GetEnvironmentVariable("ADMIN_EMAILS"), options.AdminEmails);
        options.GoogleClientIds = Split(Environment.GetEnvironmentVariable("GOOGLE_CLIENT_IDS"), options.GoogleClientIds);

        options.Validate();

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = options.Issuer,
                    ValidAudience = options.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)),
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = "role"
                };

                jwt.Events = new JwtBearerEvents
                {
                    // A refused request has to look like every other refusal in this API: a problem
                    // document with a trace id, not an empty 401 with no way to correlate it.
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        await ProblemResponses.WriteAsync(
                            context.HttpContext,
                            StatusCodes.Status401Unauthorized,
                            "Authentication required",
                            "Send a valid bearer access token in the Authorization header.");
                    },
                    OnForbidden = async context => await ProblemResponses.WriteAsync(
                        context.HttpContext,
                        StatusCodes.Status403Forbidden,
                        "Forbidden",
                        "This account is not allowed to do that.")
                };
            });

        builder.Services.AddAuthorization(authorization =>
            authorization.AddPolicy(AuthorizationPolicies.Admin, policy => policy.RequireRole(Roles.Admin)));

        return options;
    }

    private static string[] Split(string? fromEnvironment, string[] fallback)
    {
        if (string.IsNullOrWhiteSpace(fromEnvironment))
            return fallback;

        return fromEnvironment
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

/// <summary>The names of the authorization policies this API uses.</summary>
public static class AuthorizationPolicies
{
    /// <summary>Requires the administrator role.</summary>
    public const string Admin = "admin";
}
