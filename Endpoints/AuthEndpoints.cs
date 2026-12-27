using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PortfolioApi.Auth;
using PortfolioApi.Data;
using PortfolioApi.Models;

namespace PortfolioApi.Endpoints;

/// <summary>
/// The account lifecycle: register, prove the address, sign in, rotate, sign out, recover. Every
/// refusal is a problem document, and every answer that could tell a stranger whether an address
/// exists says the same thing either way.
/// </summary>
public static partial class AuthEndpoints
{
    /// <summary>Registers the auth routes under the group they are given.</summary>
    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth");

        group.MapPost("/register", RegisterAsync).RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/verify-email", VerifyEmailAsync).RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/sign-in", SignInAsync).RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/refresh", RefreshAsync).RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/sign-out", SignOutAsync);
        group.MapPost("/password/forgot", ForgotPasswordAsync).RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/password/reset", ResetPasswordAsync).RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/google", GoogleSignInAsync).RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapGet("/me", MeAsync).RequireAuthorization();

        return group;
    }

    /// <summary>Registers the account routes that are not part of the sign-in flow.</summary>
    public static RouteGroupBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/accounts");

        group.MapGet("/{id:guid}", GetAccountAsync).RequireAuthorization();

        return group;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        AppDbContext db,
        IPasswordHasher hasher,
        IEmailCodeService codes,
        IEmailSender email,
        AuthOptions options,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        var address = EmailAddress.Normalize(request.Email);
        if (address is null)
            errors["email"] = new[] { "Enter a valid email address." };

        foreach (var (field, messages) in PasswordPolicy.Validate(request.Password))
            errors[field] = messages;

        var displayName = string.IsNullOrWhiteSpace(request.DisplayName) ? null : request.DisplayName.Trim();
        if (displayName is { Length: > 80 })
            errors["displayName"] = new[] { "Display name must be 80 characters or fewer." };

        if (errors.Count > 0 || address is null || request.Password is null)
            return Results.ValidationProblem(errors);

        var user = await db.UserAccounts.FirstOrDefaultAsync(u => u.Email == address, cancellationToken);

        if (user is not null && user.EmailConfirmedAt is not null)
        {
            // Same answer as a fresh registration: telling the caller "that address is taken"
            // would turn this endpoint into a way to test which addresses have accounts.
            return Results.Accepted(value: new { status = "verification_sent" });
        }

        if (user is null)
        {
            user = new UserAccount
            {
                Email = address,
                DisplayName = displayName ?? address[..address.IndexOf('@')],
                PasswordHash = hasher.Hash(request.Password),
                CreatedAt = time.GetUtcNow(),
                Role = options.IsAdmin(address) ? Roles.Admin : Roles.User
            };

            db.UserAccounts.Add(user);
        }

        await db.SaveChangesAsync(cancellationToken);

        var code = await codes.IssueAsync(user.Id, EmailCodePurpose.VerifyEmail, cancellationToken);
        await email.SendAsync(VerificationEmail(user, code, options), cancellationToken);

        return Results.Accepted(value: new { status = "verification_sent" });
    }

    private static async Task<IResult> VerifyEmailAsync(
        VerifyEmailRequest request,
        AppDbContext db,
        IEmailCodeService codes,
        IAccessTokenIssuer issuer,
        IRefreshTokenStore tokens,
        HttpContext http,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var address = EmailAddress.Normalize(request.Email);
        if (address is null)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = new[] { "Enter a valid email address." }
            });

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["code"] = new[] { "Enter the code that was emailed to you." }
            });

        var user = await db.UserAccounts.FirstOrDefaultAsync(u => u.Email == address, cancellationToken);
        if (user is null)
            return InvalidCode();

        var result = await codes.VerifyAsync(user.Id, EmailCodePurpose.VerifyEmail, request.Code.Trim(), cancellationToken);

        switch (result)
        {
            case EmailCodeResult.Accepted:
                user.EmailConfirmedAt = time.GetUtcNow();
                user.AccessFailedCount = 0;
                user.LockoutEnd = null;
                await db.SaveChangesAsync(cancellationToken);
                return Results.Ok(await IssueSessionAsync(user, http, issuer, tokens, cancellationToken));

            case EmailCodeResult.Expired:
                return Problem(StatusCodes.Status400BadRequest, "Code expired", "That code has expired. Ask for a new one.", "code_expired");

            case EmailCodeResult.TooManyAttempts:
                return Problem(StatusCodes.Status400BadRequest, "Code burnt", "Too many wrong guesses. Ask for a new code.", "code_burnt");

            default:
                return InvalidCode();
        }
    }

    private static async Task<IResult> SignInAsync(
        SignInRequest request,
        AppDbContext db,
        IPasswordHasher hasher,
        IAccessTokenIssuer issuer,
        IRefreshTokenStore tokens,
        HttpContext http,
        AuthOptions options,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var address = EmailAddress.Normalize(request.Email);

        if (address is null || string.IsNullOrEmpty(request.Password))
            return InvalidCredentials();

        var user = await db.UserAccounts.FirstOrDefaultAsync(u => u.Email == address, cancellationToken);
        var now = time.GetUtcNow();

        // An address with no account still pays for one hash, so a wrong address and a wrong
        // password take about the same time and neither can be told apart from the outside.
        if (user is null)
        {
            hasher.Verify(DummyHash, request.Password);
            return InvalidCredentials();
        }

        if (user.LockoutEnd is { } lockedUntil && lockedUntil > now)
        {
            var seconds = (int)Math.Ceiling((lockedUntil - now).TotalSeconds);
            http.Response.Headers.RetryAfter = seconds.ToString();
            return Problem(
                StatusCodes.Status423Locked,
                "Account locked",
                $"Too many failed attempts. Try again in {seconds} seconds.",
                "account_locked");
        }

        if (user.PasswordHash is null || !hasher.Verify(user.PasswordHash, request.Password))
        {
            user.AccessFailedCount += 1;

            if (user.AccessFailedCount >= options.MaxFailedSignIns)
            {
                user.LockoutEnd = now.Add(options.LockoutDuration);
                await db.SaveChangesAsync(cancellationToken);

                http.Response.Headers.RetryAfter = ((int)options.LockoutDuration.TotalSeconds).ToString();
                return Problem(
                    StatusCodes.Status423Locked,
                    "Account locked",
                    $"Too many failed attempts. Try again in {(int)options.LockoutDuration.TotalSeconds} seconds.",
                    "account_locked");
            }

            await db.SaveChangesAsync(cancellationToken);
            return InvalidCredentials();
        }

        if (user.EmailConfirmedAt is null)
        {
            return Problem(
                StatusCodes.Status403Forbidden,
                "Email not verified",
                "Confirm your email address before signing in.",
                "email_not_verified");
        }

        user.AccessFailedCount = 0;
        user.LockoutEnd = null;

        if (hasher.NeedsRehash(user.PasswordHash))
            user.PasswordHash = hasher.Hash(request.Password);

        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(await IssueSessionAsync(user, http, issuer, tokens, cancellationToken));
    }

    private static async Task<IResult> RefreshAsync(
        RefreshRequest request,
        IRefreshTokenStore tokens,
        IAccessTokenIssuer issuer,
        HttpContext http,
        ILogger<Program> logger,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["refreshToken"] = new[] { "A refresh token is required." }
            });

        var result = await tokens.RotateAsync(request.RefreshToken.Trim(), ClientAddress(http), cancellationToken);

        if (!result.Succeeded || result.User is null || result.Token is null)
        {
            if (result.Outcome == RefreshOutcome.Reused)
            {
                // A token that was already spent came back: either it leaked or a client replayed
                // it. Either way the family is dead and the person has to sign in again.
                logger.LogWarning("Refresh token reuse detected; the whole token family was revoked");
            }

            return Problem(
                StatusCodes.Status401Unauthorized,
                "Invalid refresh token",
                "Sign in again to get a new session.",
                "invalid_refresh_token");
        }

        var access = issuer.Issue(result.User);

        return Results.Ok(new AuthResponse(
            access.Value,
            result.Token,
            (int)Math.Max(0, (access.ExpiresAt - DateTimeOffset.UtcNow).TotalSeconds),
            (int)Math.Max(0, (result.ExpiresAt - DateTimeOffset.UtcNow).TotalSeconds)));
    }

    private static async Task<IResult> SignOutAsync(
        RefreshRequest request,
        IRefreshTokenStore tokens,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
            await tokens.RevokeAsync(request.RefreshToken.Trim(), "logout", cancellationToken);

        // Signing out is idempotent: a client that lost its token has nothing to prove.
        return Results.NoContent();
    }

    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        AppDbContext db,
        IEmailCodeService codes,
        IEmailSender email,
        AuthOptions options,
        CancellationToken cancellationToken)
    {
        var address = EmailAddress.Normalize(request.Email);

        if (address is null)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = new[] { "Enter a valid email address." }
            });

        var user = await db.UserAccounts.FirstOrDefaultAsync(u => u.Email == address, cancellationToken);

        if (user is not null && user.EmailConfirmedAt is not null)
        {
            var code = await codes.IssueAsync(user.Id, EmailCodePurpose.ResetPassword, cancellationToken);
            await email.SendAsync(ResetEmail(user, code, options), cancellationToken);
        }

        // Same answer whether or not the address has an account.
        return Results.Accepted(value: new { status = "reset_sent" });
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest request,
        AppDbContext db,
        IEmailCodeService codes,
        IPasswordHasher hasher,
        IRefreshTokenStore tokens,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var errors = PasswordPolicy.Validate(request.NewPassword);
        var address = EmailAddress.Normalize(request.Email);

        if (address is null)
            errors["email"] = new[] { "Enter a valid email address." };

        if (string.IsNullOrWhiteSpace(request.Code))
            errors["code"] = new[] { "Enter the code that was emailed to you." };

        if (errors.Count > 0 || request.NewPassword is null || address is null || string.IsNullOrWhiteSpace(request.Code))
            return Results.ValidationProblem(errors);

        var user = await db.UserAccounts.FirstOrDefaultAsync(u => u.Email == address, cancellationToken);
        if (user is null)
            return InvalidCode();

        var result = await codes.VerifyAsync(user.Id, EmailCodePurpose.ResetPassword, request.Code.Trim(), cancellationToken);

        if (result != EmailCodeResult.Accepted)
            return InvalidCode();

        user.PasswordHash = hasher.Hash(request.NewPassword);
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.EmailConfirmedAt ??= time.GetUtcNow();

        await db.SaveChangesAsync(cancellationToken);

        // A reset has to end every session the old password could have started.
        await tokens.RevokeAllAsync(user.Id, "password_reset", cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> GoogleSignInAsync(
        GoogleSignInRequest request,
        AppDbContext db,
        IGoogleTokenValidator validator,
        IAccessTokenIssuer issuer,
        IRefreshTokenStore tokens,
        HttpContext http,
        AuthOptions options,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.IdToken))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["idToken"] = new[] { "A Google ID token is required." }
            });

        var identity = await validator.ValidateAsync(request.IdToken, cancellationToken);

        if (identity is null)
        {
            return Problem(
                StatusCodes.Status400BadRequest,
                "Google sign-in failed",
                options.GoogleClientIds.Length == 0
                    ? "Google sign-in is not configured on this deployment."
                    : "That Google token is not valid for this application.",
                "invalid_google_token");
        }

        var address = EmailAddress.Normalize(identity.Email);

        if (address is null || !identity.EmailVerified)
        {
            return Problem(
                StatusCodes.Status400BadRequest,
                "Google sign-in failed",
                "Google did not confirm that address.",
                "google_email_unverified");
        }

        var user = await db.UserAccounts.FirstOrDefaultAsync(u => u.GoogleSubject == identity.Subject, cancellationToken)
                   ?? await db.UserAccounts.FirstOrDefaultAsync(u => u.Email == address, cancellationToken);

        if (user is null)
        {
            user = new UserAccount
            {
                Email = address,
                DisplayName = string.IsNullOrWhiteSpace(identity.Name) ? address[..address.IndexOf('@')] : identity.Name,
                GoogleSubject = identity.Subject,
                EmailConfirmedAt = time.GetUtcNow(),
                CreatedAt = time.GetUtcNow(),
                Role = options.IsAdmin(address) ? Roles.Admin : Roles.User
            };

            db.UserAccounts.Add(user);
        }
        else
        {
            // Google has already proved the address, so an account that was waiting for a code
            // does not need one now.
            user.GoogleSubject ??= identity.Subject;
            user.EmailConfirmedAt ??= time.GetUtcNow();
        }

        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(await IssueSessionAsync(user, http, issuer, tokens, cancellationToken));
    }

    private static async Task<IResult> MeAsync(
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(principal, db, cancellationToken);

        return user is null
            ? Problem(StatusCodes.Status401Unauthorized, "Authentication required", "Sign in again.", "unknown_account")
            : Results.Ok(ToProfile(user));
    }

    private static async Task<IResult> GetAccountAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var caller = await CurrentUserAsync(principal, db, cancellationToken);

        if (caller is null)
            return Problem(StatusCodes.Status401Unauthorized, "Authentication required", "Sign in again.", "unknown_account");

        if (caller.Id != id && caller.Role != Roles.Admin)
        {
            return Problem(
                StatusCodes.Status403Forbidden,
                "Forbidden",
                "This account is not yours.",
                "not_your_account");
        }

        var account = await db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

        return account is null
            ? Problem(StatusCodes.Status404NotFound, "Account not found", "No account has that id.", "account_not_found")
            : Results.Ok(ToProfile(account));
    }

    private static async Task<AuthResponse> IssueSessionAsync(
        UserAccount user,
        HttpContext http,
        IAccessTokenIssuer issuer,
        IRefreshTokenStore tokens,
        CancellationToken cancellationToken)
    {
        var access = issuer.Issue(user);
        var (refresh, refreshExpiresAt) = await tokens.IssueAsync(user, ClientAddress(http), cancellationToken);
        var now = DateTimeOffset.UtcNow;

        return new AuthResponse(
            access.Value,
            refresh,
            (int)Math.Max(0, (access.ExpiresAt - now).TotalSeconds),
            (int)Math.Max(0, (refreshExpiresAt - now).TotalSeconds));
    }

    private static async Task<UserAccount?> CurrentUserAsync(
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var subject = principal.FindFirstValue("sub");

        return Guid.TryParse(subject, out var id)
            ? await db.UserAccounts.FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            : null;
    }

    private static object ToProfile(UserAccount user) => new
    {
        id = user.Id,
        email = user.Email,
        displayName = user.DisplayName,
        emailConfirmed = user.EmailConfirmedAt is not null,
        role = user.Role,
        createdAt = user.CreatedAt
    };

    private static EmailMessage VerificationEmail(UserAccount user, string code, AuthOptions options) => new(
        user.Email,
        "Your portfolio-api verification code",
        $"Hi {user.DisplayName},{Environment.NewLine}{Environment.NewLine}" +
        $"Your verification code is {code}. It expires in {(int)options.EmailCodeLifetime.TotalMinutes} minutes." +
        $"{Environment.NewLine}{Environment.NewLine}If you did not create an account, ignore this message.");

    private static EmailMessage ResetEmail(UserAccount user, string code, AuthOptions options) => new(
        user.Email,
        "Your portfolio-api password reset code",
        $"Hi {user.DisplayName},{Environment.NewLine}{Environment.NewLine}" +
        $"Your password reset code is {code}. It expires in {(int)options.EmailCodeLifetime.TotalMinutes} minutes." +
        $"{Environment.NewLine}{Environment.NewLine}If you did not ask to reset your password, ignore this message.");

    private static IResult InvalidCredentials() => Problem(
        StatusCodes.Status401Unauthorized,
        "Invalid credentials",
        "The email address or password is not correct.",
        "invalid_credentials");

    private static IResult InvalidCode() => Problem(
        StatusCodes.Status400BadRequest,
        "Invalid code",
        "That code is not correct or has expired.",
        "invalid_code");

    private static IResult Problem(int status, string title, string detail, string code) =>
        Results.Problem(
            title: title,
            detail: detail,
            statusCode: status,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    private static string? ClientAddress(HttpContext http)
    {
        var forwarded = http.Request.Headers["CF-Connecting-IP"].ToString();
        return forwarded.Length > 0 ? forwarded : http.Connection.RemoteIpAddress?.ToString();
    }

    /// <summary>
    /// A real PBKDF2 hash of a value nobody knows, verified against when an address has no account
    /// so that path costs the same as a wrong password.
    /// </summary>
    private static readonly string DummyHash =
        "pbkdf2-sha256$210000$" + Convert.ToBase64String(new byte[16]) + "$" + Convert.ToBase64String(new byte[32]);

    /// <summary>One valid address per request, normalized to the stored form.</summary>
    private static partial class EmailAddress
    {
        [GeneratedRegex(@"^[^@\s]+@[^@\s.]+(\.[^@\s.]+)*\.[A-Za-z]{2,}$")]
        private static partial Regex Pattern();

        public static string? Normalize(string? raw)
        {
            var value = raw?.Trim().ToLowerInvariant();

            if (string.IsNullOrEmpty(value) || value.Length > 180)
                return null;

            return Pattern().IsMatch(value) ? value : null;
        }
    }
}

/// <summary>The body of a registration request.</summary>
public sealed record RegisterRequest(string? Email, string? Password, string? DisplayName);

/// <summary>The body of an email verification request.</summary>
public sealed record VerifyEmailRequest(string? Email, string? Code);

/// <summary>The body of a password sign-in request.</summary>
public sealed record SignInRequest(string? Email, string? Password);

/// <summary>The body of a refresh or sign-out request.</summary>
public sealed record RefreshRequest(string? RefreshToken);

/// <summary>The body of a forgotten-password request.</summary>
public sealed record ForgotPasswordRequest(string? Email);

/// <summary>The body of a password reset request.</summary>
public sealed record ResetPasswordRequest(string? Email, string? Code, string? NewPassword);

/// <summary>The body of a Google sign-in request.</summary>
public sealed record GoogleSignInRequest(string? IdToken);

/// <summary>The session a client stores after a successful sign-in.</summary>
public sealed record AuthResponse(string AccessToken, string RefreshToken, int ExpiresIn, int RefreshExpiresIn)
{
    /// <summary>Always "Bearer": the scheme the Authorization header has to use.</summary>
    public string TokenType => "Bearer";
}
