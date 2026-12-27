namespace PortfolioApi.Models;

/// <summary>
/// A person who can sign in. Email is the identity: it is stored lower-cased and trimmed, and a
/// unique index keeps two accounts from claiming the same address.
/// </summary>
public class UserAccount
{
    /// <summary>The primary key; also the JWT subject claim.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The sign-in address, already normalized to lower case.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>What the API calls the person in a greeting or an email.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// The PBKDF2 hash of the password. Null for an account that has only ever signed in through
    /// Google, which is a real state and not a missing value.
    /// </summary>
    public string? PasswordHash { get; set; }

    /// <summary>When the account was created, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Set once the emailed code is accepted. Sign-in refuses an account without it.</summary>
    public DateTimeOffset? EmailConfirmedAt { get; set; }

    /// <summary>
    /// Google's stable subject identifier for this person. Unique when present, so a second
    /// sign-in through Google finds the same row instead of creating a twin.
    /// </summary>
    public string? GoogleSubject { get; set; }

    /// <summary>Consecutive failed password attempts since the last success. Drives the lockout.</summary>
    public int AccessFailedCount { get; set; }

    /// <summary>While this is in the future the account refuses password sign-in without checking it.</summary>
    public DateTimeOffset? LockoutEnd { get; set; }

    /// <summary>One of <see cref="Roles"/>.</summary>
    public string Role { get; set; } = Roles.User;
}

/// <summary>
/// One issued refresh token. The plaintext token never reaches the database: only its SHA-256 hash
/// does, so a leaked backup cannot be replayed against the API.
/// </summary>
public class RefreshToken
{
    /// <summary>The primary key.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The account this token can refresh.</summary>
    public Guid UserId { get; set; }

    /// <summary>The account, for the queries that need it without a second round trip.</summary>
    public UserAccount? User { get; set; }

    /// <summary>Lower-case hex SHA-256 of the token the client holds. Unique, and the lookup key.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>
    /// The chain this token belongs to. A rotation keeps the family, so presenting a token that was
    /// already rotated can revoke every descendant in one update.
    /// </summary>
    public Guid FamilyId { get; set; }

    /// <summary>When the token was issued.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>After this the token is refused even if nobody revoked it.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>When the token stopped being usable. Null means it is still live.</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Why it stopped: <c>rotated</c>, <c>logout</c>, <c>password_reset</c>, <c>expired</c> or <c>reuse_detected</c>.</summary>
    public string? RevokedReason { get; set; }

    /// <summary>The hash of the token that replaced this one during rotation.</summary>
    public string? ReplacedByTokenHash { get; set; }

    /// <summary>The caller address the token was issued to, when the host could see it.</summary>
    public string? CreatedByIp { get; set; }
}

/// <summary>
/// A one-time code sent by email, stored hashed and single-use. A row is never reused: issuing a new
/// code for the same purpose closes the previous one.
/// </summary>
public class EmailCode
{
    /// <summary>The primary key.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The account the code belongs to.</summary>
    public Guid UserId { get; set; }

    /// <summary>What the code authorizes, as named by <see cref="EmailCodePurpose"/>.</summary>
    public string Purpose { get; set; } = EmailCodePurpose.VerifyEmail;

    /// <summary>Lower-case hex SHA-256 of the six digits that were mailed.</summary>
    public string CodeHash { get; set; } = string.Empty;

    /// <summary>When the code was issued.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>After this the code is refused.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>When the code stopped being usable, for any reason.</summary>
    public DateTimeOffset? ConsumedAt { get; set; }

    /// <summary>How many wrong guesses this code has taken.</summary>
    public int Attempts { get; set; }
}

/// <summary>The purposes an emailed code can have.</summary>
public static class EmailCodePurpose
{
    /// <summary>Proves the person can read the address they registered with.</summary>
    public const string VerifyEmail = "verify_email";

    /// <summary>Lets the holder set a new password.</summary>
    public const string ResetPassword = "reset_password";
}

/// <summary>The role names the API authorizes against.</summary>
public static class Roles
{
    /// <summary>An ordinary account: it can read and change only its own data.</summary>
    public const string User = "user";

    /// <summary>An account that may read the contact inbox and other people's accounts.</summary>
    public const string Admin = "admin";
}
