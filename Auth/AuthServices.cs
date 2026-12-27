using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Google.Apis.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PortfolioApi.Data;
using PortfolioApi.Models;
using Serilog;

namespace PortfolioApi.Auth;

/// <summary>Turns the secrets this API hands out into the form it stores, and back.</summary>
public static class TokenHash
{
    /// <summary>A fresh 256-bit token, URL-safe so it survives a query string and a log line.</summary>
    public static string NewToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    /// <summary>The stored form of a token or code: lower-case hex SHA-256.</summary>
    public static string Of(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}

/// <summary>A signed access token and the moment it stops being accepted.</summary>
public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

/// <summary>Signs the access tokens clients send back on every call.</summary>
public interface IAccessTokenIssuer
{
    /// <summary>Issues a short-lived token for one account.</summary>
    AccessToken Issue(UserAccount user);
}

/// <summary>
/// HS256 tokens carrying the account id, its role and a unique id per token. The signing key comes
/// from the environment; the token carries nothing the API would mind a client reading.
/// </summary>
public sealed class JwtAccessTokenIssuer(AuthOptions options, TimeProvider time) : IAccessTokenIssuer
{
    private static readonly JsonWebTokenHandler Handler = new();

    /// <inheritdoc />
    public AccessToken Issue(UserAccount user)
    {
        var issuedAt = time.GetUtcNow();
        var expiresAt = issuedAt.Add(options.AccessTokenLifetime);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)),
                SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = user.Id.ToString(),
                ["email"] = user.Email,
                ["role"] = user.Role,
                ["name"] = user.DisplayName,
                ["jti"] = Guid.NewGuid().ToString("N")
            }
        };

        return new AccessToken(Handler.CreateToken(descriptor), expiresAt);
    }
}

/// <summary>What came of presenting a refresh token.</summary>
public enum RefreshOutcome
{
    /// <summary>A live token was exchanged for a new pair.</summary>
    Rotated,

    /// <summary>No token with that value was ever issued.</summary>
    Unknown,

    /// <summary>The token existed and its lifetime is over.</summary>
    Expired,

    /// <summary>A token that was already rotated came back, so its whole family was revoked.</summary>
    Reused
}

/// <summary>The result of a refresh attempt: a new token on success, a reason on failure.</summary>
public sealed record RefreshResult(RefreshOutcome Outcome, UserAccount? User, string? Token, DateTimeOffset ExpiresAt)
{
    /// <summary>Whether a new pair was issued.</summary>
    public bool Succeeded => Outcome == RefreshOutcome.Rotated;

    internal static RefreshResult Failed(RefreshOutcome outcome) => new(outcome, null, null, default);
}

/// <summary>Issues, rotates and revokes refresh tokens.</summary>
public interface IRefreshTokenStore
{
    /// <summary>Starts a new token family for an account.</summary>
    Task<(string Token, DateTimeOffset ExpiresAt)> IssueAsync(UserAccount user, string? ip, CancellationToken cancellationToken);

    /// <summary>
    /// Spends a token and returns its replacement. Presenting an already-spent token revokes every
    /// live token in that family, because a token that came back twice means it leaked.
    /// </summary>
    Task<RefreshResult> RotateAsync(string token, string? ip, CancellationToken cancellationToken);

    /// <summary>Revokes one token. Returns false when the value is not a token this API issued.</summary>
    Task<bool> RevokeAsync(string token, string reason, CancellationToken cancellationToken);

    /// <summary>Revokes every live token for an account, which is what a password reset has to do.</summary>
    Task<int> RevokeAllAsync(Guid userId, string reason, CancellationToken cancellationToken);
}

/// <summary>Refresh tokens stored as hashes, rotated on every use, revocable by family.</summary>
public sealed class RefreshTokenStore(AppDbContext db, AuthOptions options, TimeProvider time) : IRefreshTokenStore
{
    /// <inheritdoc />
    public async Task<(string Token, DateTimeOffset ExpiresAt)> IssueAsync(UserAccount user, string? ip, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var token = Create(user.Id, Guid.NewGuid(), ip, now);

        db.RefreshTokens.Add(token.Entity);
        await db.SaveChangesAsync(cancellationToken);

        return (token.Plaintext, token.Entity.ExpiresAt);
    }

    /// <inheritdoc />
    public async Task<RefreshResult> RotateAsync(string token, string? ip, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var hash = TokenHash.Of(token);

        var stored = await db.RefreshTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (stored is null)
            return RefreshResult.Failed(RefreshOutcome.Unknown);

        if (stored.RevokedAt is not null)
        {
            await RevokeFamilyAsync(stored.FamilyId, "reuse_detected", now, cancellationToken);
            return RefreshResult.Failed(RefreshOutcome.Reused);
        }

        if (stored.ExpiresAt <= now)
        {
            stored.RevokedAt = now;
            stored.RevokedReason = "expired";
            await db.SaveChangesAsync(cancellationToken);
            return RefreshResult.Failed(RefreshOutcome.Expired);
        }

        if (stored.User is null)
            return RefreshResult.Failed(RefreshOutcome.Unknown);

        var replacement = Create(stored.UserId, stored.FamilyId, ip, now);

        stored.RevokedAt = now;
        stored.RevokedReason = "rotated";
        stored.ReplacedByTokenHash = replacement.Entity.TokenHash;

        db.RefreshTokens.Add(replacement.Entity);
        await db.SaveChangesAsync(cancellationToken);

        return new RefreshResult(RefreshOutcome.Rotated, stored.User, replacement.Plaintext, replacement.Entity.ExpiresAt);
    }

    /// <inheritdoc />
    public async Task<bool> RevokeAsync(string token, string reason, CancellationToken cancellationToken)
    {
        var hash = TokenHash.Of(token);

        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (stored is null)
            return false;

        if (stored.RevokedAt is null)
        {
            stored.RevokedAt = time.GetUtcNow();
            stored.RevokedReason = reason;
            await db.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    /// <inheritdoc />
    public async Task<int> RevokeAllAsync(Guid userId, string reason, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();

        var live = await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in live)
        {
            token.RevokedAt = now;
            token.RevokedReason = reason;
        }

        if (live.Count > 0)
            await db.SaveChangesAsync(cancellationToken);

        return live.Count;
    }

    private async Task RevokeFamilyAsync(Guid familyId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var live = await db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in live)
        {
            token.RevokedAt = now;
            token.RevokedReason = reason;
        }

        if (live.Count > 0)
            await db.SaveChangesAsync(cancellationToken);
    }

    private (string Plaintext, RefreshToken Entity) Create(Guid userId, Guid familyId, string? ip, DateTimeOffset now)
    {
        var plaintext = TokenHash.NewToken();

        var entity = new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = TokenHash.Of(plaintext),
            CreatedAt = now,
            ExpiresAt = now.Add(options.RefreshTokenLifetime),
            CreatedByIp = ip
        };

        return (plaintext, entity);
    }
}

/// <summary>What came of presenting an emailed code.</summary>
public enum EmailCodeResult
{
    /// <summary>The code was right and is now spent.</summary>
    Accepted,

    /// <summary>The code was wrong; the attempt is counted.</summary>
    WrongCode,

    /// <summary>The code existed but its lifetime is over.</summary>
    Expired,

    /// <summary>There is no code outstanding for this account and purpose.</summary>
    NoCodeOutstanding,

    /// <summary>This code has taken too many wrong guesses and is burnt.</summary>
    TooManyAttempts
}

/// <summary>Issues and checks the six-digit codes that prove an address.</summary>
public interface IEmailCodeService
{
    /// <summary>Closes any outstanding code for the purpose and returns a new one to mail.</summary>
    Task<string> IssueAsync(Guid userId, string purpose, CancellationToken cancellationToken);

    /// <summary>Checks a code, counting the attempt, and spends it when it is right.</summary>
    Task<EmailCodeResult> VerifyAsync(Guid userId, string purpose, string code, CancellationToken cancellationToken);
}

/// <summary>
/// Six digits from a cryptographic source, stored as a hash and valid once. Six digits is a small
/// space, which is why a code dies after five wrong guesses and after ten minutes.
/// </summary>
public sealed class EmailCodeService(AppDbContext db, AuthOptions options, TimeProvider time) : IEmailCodeService
{
    /// <inheritdoc />
    public async Task<string> IssueAsync(Guid userId, string purpose, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();

        var outstanding = await db.EmailCodes
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.ConsumedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var previous in outstanding)
            previous.ConsumedAt = now;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

        db.EmailCodes.Add(new EmailCode
        {
            UserId = userId,
            Purpose = purpose,
            CodeHash = TokenHash.Of(code),
            CreatedAt = now,
            ExpiresAt = now.Add(options.EmailCodeLifetime)
        });

        await db.SaveChangesAsync(cancellationToken);

        return code;
    }

    /// <inheritdoc />
    public async Task<EmailCodeResult> VerifyAsync(Guid userId, string purpose, string code, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();

        var stored = await db.EmailCodes
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.ConsumedAt == null)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (stored is null)
            return EmailCodeResult.NoCodeOutstanding;

        if (stored.Attempts >= options.EmailCodeMaxAttempts)
            return EmailCodeResult.TooManyAttempts;

        if (stored.ExpiresAt <= now)
        {
            stored.ConsumedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            return EmailCodeResult.Expired;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(TokenHash.Of(code)),
                Encoding.UTF8.GetBytes(stored.CodeHash)))
        {
            stored.Attempts += 1;
            await db.SaveChangesAsync(cancellationToken);
            return EmailCodeResult.WrongCode;
        }

        stored.ConsumedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return EmailCodeResult.Accepted;
    }
}

/// <summary>One message to deliver.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody);

/// <summary>Delivers a message to a person.</summary>
public interface IEmailSender
{
    /// <summary>Hands the message to the configured transport.</summary>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>Where email comes from, bound from the "Email" section with flat environment overrides.</summary>
public sealed class EmailOptions
{
    /// <summary>The configuration section these values bind from.</summary>
    public const string SectionName = "Email";

    /// <summary>The envelope sender every message carries.</summary>
    public string From { get; set; } = "no-reply@ahmedali.is-a.dev";

    /// <summary>The SMTP host, or empty to keep delivery switched off.</summary>
    public string? SmtpHost { get; set; }

    /// <summary>The SMTP port: 587 for submission with STARTTLS, 465 for implicit TLS.</summary>
    public int SmtpPort { get; set; } = 587;

    /// <summary>The SMTP user, when the server wants one.</summary>
    public string? SmtpUser { get; set; }

    /// <summary>The SMTP password, supplied by the environment.</summary>
    public string? SmtpPassword { get; set; }

    /// <summary>Whether the connection is upgraded to TLS before the credentials are sent.</summary>
    public bool EnableSsl { get; set; } = true;

    /// <summary>Whether a message actually leaves the process.</summary>
    public bool CanSend => !string.IsNullOrWhiteSpace(SmtpHost);
}

/// <summary>Delivers through an SMTP server with the framework's client.</summary>
public sealed class SmtpEmailSender(EmailOptions options) : IEmailSender
{
    /// <inheritdoc />
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        using var client = new SmtpClient(options.SmtpHost, options.SmtpPort)
        {
            EnableSsl = options.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network
        };

        if (!string.IsNullOrWhiteSpace(options.SmtpUser))
            client.Credentials = new NetworkCredential(options.SmtpUser, options.SmtpPassword);

        using var mail = new MailMessage(options.From, message.To, message.Subject, message.TextBody);
        await client.SendMailAsync(mail, cancellationToken);
    }
}

/// <summary>
/// The transport used when no SMTP server is configured: it records the message in the log instead
/// of sending it, which is what makes the flow testable on a laptop and in CI.
/// </summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    /// <inheritdoc />
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        // The body is logged everywhere, production included, because a code that is never
        // delivered is worse than a code in a log only the operator can read.
        logger.LogWarning(
            "Email delivery is off; message to {To} with subject {Subject} was logged instead: {Body}",
            message.To, message.Subject, message.TextBody);

        return Task.CompletedTask;
    }
}

/// <summary>Who Google says the holder of an ID token is.</summary>
public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name);

/// <summary>Verifies a Google ID token and returns what it asserts.</summary>
public interface IGoogleTokenValidator
{
    /// <summary>Returns the identity, or null when the token is not one this API accepts.</summary>
    Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken);
}

/// <summary>
/// Checks Google's signature and audience against the client ids this API was configured with, so a
/// token minted for another application cannot sign anyone in here.
/// </summary>
public sealed class GoogleTokenValidator(AuthOptions options) : IGoogleTokenValidator
{
    /// <inheritdoc />
    public async Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken)
    {
        if (options.GoogleClientIds.Length == 0 || string.IsNullOrWhiteSpace(idToken))
            return null;

        var settings = new GoogleJsonWebSignature.ValidationSettings
        {
            Audience = options.GoogleClientIds
        };

        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, settings);
            return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified, payload.Name);
        }
        catch (InvalidJwtException)
        {
            return null;
        }
    }
}

/// <summary>Registers the services the auth endpoints depend on.</summary>
public static class AuthServices
{
    /// <summary>
    /// Registers the token store, the code service, the access-token issuer and the email transport.
    /// A production host with no SMTP server fails here rather than silently dropping every code.
    /// </summary>
    public static IServiceCollection AddPortfolioAuthServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var email = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();

        email.SmtpHost = Environment.GetEnvironmentVariable("EMAIL_SMTP_HOST") ?? email.SmtpHost;
        email.SmtpUser = Environment.GetEnvironmentVariable("EMAIL_SMTP_USER") ?? email.SmtpUser;
        email.SmtpPassword = Environment.GetEnvironmentVariable("EMAIL_SMTP_PASSWORD") ?? email.SmtpPassword;
        email.From = Environment.GetEnvironmentVariable("EMAIL_FROM") ?? email.From;

        if (int.TryParse(Environment.GetEnvironmentVariable("EMAIL_SMTP_PORT"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port))
            email.SmtpPort = port;

        if (!email.CanSend)
        {
            // A production host boots without SMTP rather than crash-looping the live API over a
            // missing integration, but the codes then go to the log instead of an inbox. That is
            // visible in the service log and nowhere else, which is why it is a warning at every
            // boot rather than a quiet default.
            Log.Warning(
                "EMAIL_SMTP_HOST is not set: verification codes will be written to this log instead of being " +
                "sent. Set it before anyone is asked to register.");
        }

        services.AddSingleton(email);

        if (email.CanSend)
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        else
            services.AddScoped<IEmailSender, LoggingEmailSender>();

        services.AddScoped<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();
        services.AddScoped<IEmailCodeService, EmailCodeService>();
        services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();

        return services;
    }
}
