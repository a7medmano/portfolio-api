using System.ComponentModel.DataAnnotations;

namespace PortfolioApi.Models;

public class ContactMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Subject { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsRead { get; set; }
    /// <summary>How to reach the sender: "email" or "phone". Null on rows written before this existed.</summary>
    public string? ContactKind { get; set; }
    public string? Source { get; set; }
    public string? ClientHash { get; set; }
}

public class Project
{
    public int Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string[] TechStack { get; set; } = Array.Empty<string>();
    public string? ImageUrl { get; set; }
    public string? LiveUrl { get; set; }
    public string? RepoUrl { get; set; }
    // Added for the portfolio content wiring. All nullable or empty-by-default so
    // existing rows and the contact endpoint are untouched.
    public string? SummaryAr { get; set; }
    public string? AltText { get; set; }
    public string? AltTextAr { get; set; }
    public string? AriaLabel { get; set; }
    public string? AriaLabelAr { get; set; }
    public string[] FeaturesEn { get; set; } = Array.Empty<string>();
    public string[] FeaturesAr { get; set; } = Array.Empty<string>();
    public string? PreviewUrl { get; set; }
    public bool Featured { get; set; }
    public int? Year { get; set; }
    public int SortOrder { get; set; }
}

public class Skill
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}

public class Service
{
    public int Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public string[] Bullets { get; set; } = Array.Empty<string>();
    public int SortOrder { get; set; }
}
