using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;
using PortfolioApi.Models;

namespace PortfolioApi.Endpoints;

/// <summary>The contact form: the one route on this API a stranger can write to.</summary>
public static partial class ContactEndpoints
{
    [GeneratedRegex(@"^[^@\s]+@[^@\s.]+(\.[^@\s.]+)*\.[A-Za-z]{2,}$")]
    private static partial Regex EmailPattern();

    /// <summary>Maps the unversioned contact routes the deployed site calls.</summary>
    public static void MapContactEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/contact");

        group.MapPost("", SubmitAsync).RequireRateLimiting("contact");
        group.MapGet("/messages", ListAsync);
        group.MapPost("/messages/{id:guid}/read", MarkReadAsync);
    }

    private static async Task<IResult> SubmitAsync(
        ContactRequest request,
        AppDbContext db,
        HttpContext http,
        ContactLimits limits,
        ILogger<Program> logger,
        CancellationToken cancellationToken)
    {
        // Honeypot: a real person never fills the hidden field. Accept quietly so bots learn nothing.
        if (!string.IsNullOrWhiteSpace(request.Website))
            return Results.Accepted(value: new { received = true });

        // The budget is on every answer, including a validation refusal, so a client can see
        // where it stands before it is blocked.
        var caller = http.Request.Headers["CF-Connecting-IP"].ToString() is { Length: > 0 } cf
            ? cf
            : http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var before = limits.Peek(caller);
        http.Response.Headers["RateLimit-Limit"] = ContactLimits.AcceptedPerWindow.ToString();
        http.Response.Headers["RateLimit-Remaining"] = before.Remaining.ToString();
        http.Response.Headers["RateLimit-Reset"] = before.ResetSeconds.ToString();
        http.Response.Headers["RateLimit-Policy"] = $"{ContactLimits.AcceptedPerWindow};w={(int)ContactLimits.Window.TotalSeconds}";

        var errors = Validate(request, out var contact, out var contactKind);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        // Only a message that would actually be stored counts against the five per window.
        var budget = limits.TryAccept(caller);
        http.Response.Headers["RateLimit-Remaining"] = budget.Remaining.ToString();
        if (!budget.Allowed)
        {
            http.Response.Headers.RetryAfter = budget.ResetSeconds.ToString();
            return Results.Problem(
                title: "Too many requests",
                detail: $"The contact form accepts five messages every ten minutes. Try again in {budget.ResetSeconds} seconds.",
                statusCode: StatusCodes.Status429TooManyRequests,
                extensions: new Dictionary<string, object?> { ["traceId"] = http.TraceIdentifier });
        }

        var message = new ContactMessage
        {
            // Name is optional: an absent name is stored empty, never invented from the address.
            Name = request.Name?.Trim() ?? string.Empty,
            Email = contact!,
            ContactKind = contactKind,
            Subject = string.IsNullOrWhiteSpace(request.Subject) ? null : request.Subject.Trim(),
            Message = request.Message!.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
            Source = string.IsNullOrWhiteSpace(request.Source) ? "portfolio" : request.Source!.Trim(),
            ClientHash = HashClient(http.Connection.RemoteIpAddress?.ToString())
        };

        db.ContactMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Contact message {Id} stored from {Kind} {Contact}", message.Id, message.ContactKind, message.Email);

        // No Location header: the only route that serves a single message needs an admin
        // key, so advertising it would point clients at a 404.
        return Results.Json(new
        {
            id = message.Id,
            receivedAt = message.CreatedAt,
            contactKind = message.ContactKind,
            message = "Thanks, your message is in. Ahmed will get back to you."
        }, statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> ListAsync(
        HttpContext http,
        AppDbContext db,
        bool? unreadOnly,
        int? limit,
        CancellationToken cancellationToken)
    {
        if (!AdminKey.IsAuthorized(http))
            return Results.Unauthorized();

        var query = db.ContactMessages.AsNoTracking().AsQueryable();
        if (unreadOnly is true)
            query = query.Where(m => !m.IsRead);

        var take = Math.Clamp(limit ?? 50, 1, 200);
        var messages = await query.OrderByDescending(m => m.CreatedAt).Take(take).ToListAsync(cancellationToken);

        return Results.Ok(new
        {
            count = messages.Count,
            messages = messages.Select(m => new
            {
                id = m.Id,
                name = m.Name,
                email = m.Email,
                subject = m.Subject,
                message = m.Message,
                createdAt = m.CreatedAt,
                isRead = m.IsRead,
                contactKind = m.ContactKind,
                source = m.Source
            })
        });
    }

    private static async Task<IResult> MarkReadAsync(
        Guid id,
        HttpContext http,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!AdminKey.IsAuthorized(http))
            return Results.Unauthorized();

        var message = await db.ContactMessages.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (message is null)
            return Results.NotFound(new { error = "message_not_found", id });

        message.IsRead = true;
        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(new { id = message.Id, isRead = message.IsRead });
    }

    private static Dictionary<string, string[]> Validate(
        ContactRequest request,
        out string? contact,
        out string? contactKind)
    {
        var errors = new Dictionary<string, string[]>();
        contact = null;
        contactKind = null;

        // Name is optional. When it is given it still has to be a usable length.
        if (!string.IsNullOrWhiteSpace(request.Name))
        {
            var name = request.Name.Trim();
            if (name.Length < 2 || name.Length > 100)
                errors["name"] = new[] { "Name must be between 2 and 100 characters." };
        }

        // One field, either an email address or a phone number. The API decides which;
        // it never trusts a flag from the browser about what the visitor typed.
        var raw = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            errors["email"] = new[] { "An email address or phone number is required." };
        }
        else if (raw.Contains('@'))
        {
            // A TLD of one letter or a bracketed IP literal can never receive mail.
            if (raw.Length > 180 || raw.Contains('[') || raw.Contains(']') || !EmailPattern().IsMatch(raw))
                errors["email"] = new[] { "Enter a valid email address or phone number." };
            else
            {
                contact = raw.ToLowerInvariant();
                contactKind = "email";
            }
        }
        else
        {
            var phone = NormalizePhone(raw);
            if (phone is null)
                errors["email"] = new[] { "Enter a valid email address or phone number." };
            else
            {
                contact = phone;
                contactKind = "phone";
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Subject) && request.Subject.Trim().Length > 150)
            errors["subject"] = new[] { "Subject must be 150 characters or fewer." };

        if (string.IsNullOrWhiteSpace(request.Message))
            errors["message"] = new[] { "Message is required." };
        else if (request.Message.Trim().Length < 10)
            errors["message"] = new[] { "Message must be at least 10 characters." };
        else if (request.Message.Trim().Length > 2000)
            errors["message"] = new[] { "Message must be 2000 characters or fewer." };

        return errors;
    }

    /// <summary>
    /// Turns whatever a person typed into one stored form: digits only, a leading +, and
    /// Egypt's local 01xxxxxxxxx shape mapped to +201xxxxxxxxx. Returns null when the number
    /// cannot be a real one, so it is rejected the same way a bad email address is.
    /// </summary>
    private static string? NormalizePhone(string raw)
    {
        var digits = new StringBuilder(raw.Length);
        var leadingPlus = false;
        var seenDigit = false;

        foreach (var ch in raw)
        {
            // char.IsDigit is true for every Unicode digit, so Arabic-Indic numerals were
            // accepted and stored as-is: a number nobody can dial. Map the two Arabic digit
            // ranges to ASCII, and treat any other non-ASCII digit as not-a-phone-number.
            var digit = ch switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (ch - '\u0660')), // ٠١٢٣٤٥٦٧٨٩
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - '\u06F0')), // ۰۱۲۳۴۵۶۷۸۹
                >= '0' and <= '9' => ch,
                _ => '\0'
            };

            if (digit != '\0')
            {
                digits.Append(digit);
                seenDigit = true;
                continue;
            }

            if (char.IsDigit(ch))
                return null; // some other script's digits: not a dialable number

            if (ch is ' ' or '-' or '(' or ')' or '.' or '\u00A0' or '/')
                continue;

            if (ch == '+' && !seenDigit && digits.Length == 0 && !leadingPlus)
            {
                leadingPlus = true;
                continue;
            }

            return null; // a letter or other punctuation: not a phone number
        }

        var number = digits.ToString();
        if (number.Length == 0)
            return null;

        // International prefix written as 00.
        if (!leadingPlus && number.StartsWith("00", StringComparison.Ordinal))
        {
            number = number[2..];
            leadingPlus = true;
        }

        // An Egyptian number written with its trunk zero: 01xxxxxxxxx -> 201xxxxxxxxx, and any
        // other 0xxxxxxxxx -> 20xxxxxxxxx. A bare ten-digit number is not a local Egyptian mobile,
        // so it is not treated as one.
        //
        // This used to return early, which skipped the checks below: "00000000000" was accepted and
        // stored as +200000000000, a contact nobody could ever answer. It now becomes international
        // here and has to pass the same mobile check as every other number.
        if (!leadingPlus && number.StartsWith('0') && number.Length is >= 9 and <= 11)
        {
            number = "20" + number[1..];
            leadingPlus = true;
        }

        if (number.Length < 8 || number.Length > 15)
            return null;

        var normalized = "+" + number;

        // Only a real Egyptian mobile passes: +20, then 1, then 0/1/2/5, then eight digits.
        // That rejects all-zeros, arbitrary ten-digit numbers and everything else that merely
        // had the right number of digits.
        if (normalized.StartsWith("+20", StringComparison.Ordinal))
        {
            if (!EgyptianMobile().IsMatch(normalized))
                return null;
            if (IsDegenerate(normalized))
                return null;
            return normalized;
        }

        return null;
    }

    [GeneratedRegex(@"^\+201[0125]\d{8}$")]
    private static partial Regex EgyptianMobile();

    /// <summary>All the same digit, or a straight run up or down: not a real number.</summary>
    private static bool IsDegenerate(string number)
    {
        var digits = number.TrimStart('+');
        if (digits.Distinct().Count() == 1)
            return true;

        var ascending = true;
        var descending = true;
        for (var i = 1; i < digits.Length; i++)
        {
            if (digits[i] - digits[i - 1] != 1) ascending = false;
            if (digits[i] - digits[i - 1] != -1) descending = false;
        }
        return ascending || descending;
    }

    private static string? HashClient(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip))
            return null;

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(ip));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }
}

/// <summary>What a visitor submits from the contact form.</summary>
public sealed class ContactRequest
{
    /// <summary>Optional. An absent name is stored empty.</summary>
    public string? Name { get; set; }
    /// <summary>An email address or a phone number; the API works out which.</summary>
    public string? Email { get; set; }
    /// <summary>Optional subject line, at most 150 characters.</summary>
    public string? Subject { get; set; }
    /// <summary>The message itself, 10 to 2000 characters.</summary>
    public string? Message { get; set; }
    /// <summary>Which page the form was sent from; defaults to "portfolio".</summary>
    public string? Source { get; set; }
    /// <summary>The honeypot: a hidden field only a script fills in.</summary>
    public string? Website { get; set; }
}

/// <summary>The shared secret that gates the message inbox.</summary>
public static class AdminKey
{
    /// <summary>Whether the request carries the configured key, compared in constant time.</summary>
    public static bool IsAuthorized(HttpContext http)
    {
        var expected = Environment.GetEnvironmentVariable("CONTACT_ADMIN_KEY");
        if (string.IsNullOrWhiteSpace(expected))
            return false;

        var provided = http.Request.Headers["X-Admin-Key"].ToString();
        if (string.IsNullOrEmpty(provided))
            return false;

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(provided);

        return expectedBytes.Length == providedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }
}
