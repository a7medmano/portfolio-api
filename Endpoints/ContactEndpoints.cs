using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PortfolioApi.Data;
using PortfolioApi.Models;

namespace PortfolioApi.Endpoints;

public static partial class ContactEndpoints
{
    [GeneratedRegex(@"^[^@\s]+@[^@\s.]+(\.[^@\s.]+)+$")]
    private static partial Regex EmailPattern();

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
        ILogger<Program> logger,
        CancellationToken cancellationToken)
    {
        // Honeypot: a real person never fills the hidden field. Accept quietly so bots learn nothing.
        if (!string.IsNullOrWhiteSpace(request.Website))
            return Results.Accepted(value: new { received = true });

        var errors = Validate(request);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var message = new ContactMessage
        {
            Name = request.Name!.Trim(),
            Email = request.Email!.Trim().ToLowerInvariant(),
            Subject = string.IsNullOrWhiteSpace(request.Subject) ? null : request.Subject.Trim(),
            Message = request.Message!.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
            Source = string.IsNullOrWhiteSpace(request.Source) ? "portfolio" : request.Source!.Trim(),
            ClientHash = HashClient(http.Connection.RemoteIpAddress?.ToString())
        };

        db.ContactMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Contact message {Id} stored from {Email}", message.Id, message.Email);

        return Results.Created($"/api/contact/messages/{message.Id}", new
        {
            id = message.Id,
            receivedAt = message.CreatedAt,
            message = "Thanks, your message is in. Ahmed will reply by email."
        });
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

    private static Dictionary<string, string[]> Validate(ContactRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Name))
            errors["name"] = new[] { "Name is required." };
        else if (request.Name.Trim().Length < 2 || request.Name.Trim().Length > 100)
            errors["name"] = new[] { "Name must be between 2 and 100 characters." };

        if (string.IsNullOrWhiteSpace(request.Email))
            errors["email"] = new[] { "Email is required." };
        else if (request.Email.Trim().Length > 180 || !EmailPattern().IsMatch(request.Email.Trim()))
            errors["email"] = new[] { "Enter a valid email address." };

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

    private static string? HashClient(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip))
            return null;

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(ip));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }
}

public sealed class ContactRequest
{
    public string? Name { get; set; }
    public string? Email { get; set; }
    public string? Subject { get; set; }
    public string? Message { get; set; }
    public string? Source { get; set; }
    public string? Website { get; set; }
}

public static class AdminKey
{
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
