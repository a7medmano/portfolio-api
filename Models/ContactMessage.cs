using System.ComponentModel.DataAnnotations;

namespace PortfolioApi.Models;

/// <summary>A message sent from the portfolio's contact form.</summary>
public class ContactMessage
{
    /// <summary>The primary key.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The sender's name, empty when they left it out.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>The address or phone number the sender can be reached at, in stored form.</summary>
    public string Email { get; set; } = string.Empty;
    /// <summary>Optional subject line.</summary>
    public string? Subject { get; set; }
    /// <summary>The message body.</summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>When it arrived, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Whether the inbox has opened it.</summary>
    public bool IsRead { get; set; }
    /// <summary>How to reach the sender: "email" or "phone". Null on rows written before this existed.</summary>
    public string? ContactKind { get; set; }
    /// <summary>Which page the form was sent from.</summary>
    public string? Source { get; set; }
    /// <summary>A truncated hash of the sender's address: enough to spot abuse, not the address itself.</summary>
    public string? ClientHash { get; set; }
}

/// <summary>A project the portfolio site lists.</summary>
public class Project
{
    /// <summary>The primary key.</summary>
    public int Id { get; set; }
    /// <summary>The URL segment the site addresses it by.</summary>
    public string Slug { get; set; } = string.Empty;
    /// <summary>The name shown on the card.</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>The short description the card shows.</summary>
    public string Summary { get; set; } = string.Empty;
    /// <summary>The longer description the details page shows.</summary>
    public string Description { get; set; } = string.Empty;
    /// <summary>The group the project is filed under.</summary>
    public string Category { get; set; } = string.Empty;
    /// <summary>The technologies named on the card.</summary>
    public string[] TechStack { get; set; } = Array.Empty<string>();
    /// <summary>The card image.</summary>
    public string? ImageUrl { get; set; }
    /// <summary>The deployed demo, when there is one.</summary>
    public string? LiveUrl { get; set; }
    /// <summary>The source repository, when it is public.</summary>
    public string? RepoUrl { get; set; }
    // Added for the portfolio content wiring. All nullable or empty-by-default so
    // existing rows and the contact endpoint are untouched.
    /// <summary>The Arabic summary.</summary>
    public string? SummaryAr { get; set; }
    /// <summary>The image description for screen readers.</summary>
    public string? AltText { get; set; }
    /// <summary>The Arabic image description.</summary>
    public string? AltTextAr { get; set; }
    /// <summary>The accessible name of the card's link.</summary>
    public string? AriaLabel { get; set; }
    /// <summary>The Arabic accessible name.</summary>
    public string? AriaLabelAr { get; set; }
    /// <summary>The English feature bullets.</summary>
    public string[] FeaturesEn { get; set; } = Array.Empty<string>();
    /// <summary>The Arabic feature bullets.</summary>
    public string[] FeaturesAr { get; set; } = Array.Empty<string>();
    /// <summary>The scrolling preview image the card animates.</summary>
    public string? PreviewUrl { get; set; }
    /// <summary>Whether the home page shows it.</summary>
    public bool Featured { get; set; }
    /// <summary>The year it shipped.</summary>
    public int? Year { get; set; }
    /// <summary>The order the site renders it in.</summary>
    public int SortOrder { get; set; }
}

/// <summary>One skill on the stack list.</summary>
public class Skill
{
    /// <summary>The primary key.</summary>
    public int Id { get; set; }
    /// <summary>The skill as it is written on the site.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>The group it appears under.</summary>
    public string Category { get; set; } = string.Empty;
    /// <summary>The order it appears in inside its group.</summary>
    public int SortOrder { get; set; }
}

/// <summary>A service offered on the site.</summary>
public class Service
{
    /// <summary>The primary key.</summary>
    public int Id { get; set; }
    /// <summary>The URL segment the site addresses it by.</summary>
    public string Slug { get; set; } = string.Empty;
    /// <summary>The service's name.</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>What the service covers.</summary>
    public string Description { get; set; } = string.Empty;
    /// <summary>The icon key the site maps to an image.</summary>
    public string Icon { get; set; } = string.Empty;
    /// <summary>The points listed under the service.</summary>
    public string[] Bullets { get; set; } = Array.Empty<string>();
    /// <summary>The order the site renders it in.</summary>
    public int SortOrder { get; set; }
}
