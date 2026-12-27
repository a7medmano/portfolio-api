using Microsoft.EntityFrameworkCore;
using PortfolioApi.Models;

namespace PortfolioApi.Data;

/// <summary>The database context: one session over the portfolio's tables.</summary>
public class AppDbContext : DbContext
{
    /// <summary>Creates the context with the options the host resolved.</summary>
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    /// <summary>Messages visitors sent from the contact form.</summary>
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();
    /// <summary>Portfolio projects the site renders.</summary>
    public DbSet<Project> Projects => Set<Project>();
    /// <summary>Individual skills, grouped by category when they are read.</summary>
    public DbSet<Skill> Skills => Set<Skill>();
    /// <summary>Services offered, with their bullet points.</summary>
    public DbSet<Service> Services => Set<Service>();
    /// <summary>Accounts that can sign in.</summary>
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();
    /// <summary>Refresh tokens, stored as hashes and rotated on every use.</summary>
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    /// <summary>One-time codes emailed to prove an address or reset a password.</summary>
    public DbSet<EmailCode> EmailCodes => Set<EmailCode>();

    /// <summary>Configures tables, keys, indexes and column limits.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ContactMessage>(e =>
        {
            e.ToTable("contact_messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Email).HasMaxLength(200).IsRequired();
            e.Property(x => x.Subject).HasMaxLength(160);
            e.Property(x => x.Message).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Source).HasMaxLength(60);
            e.Property(x => x.ClientHash).HasMaxLength(64);
            e.Property(x => x.ContactKind).HasMaxLength(10);
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<Project>(e =>
        {
            e.ToTable("projects");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Title).HasMaxLength(160).IsRequired();
            e.Property(x => x.Summary).HasMaxLength(600).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Category).HasMaxLength(80).IsRequired();
            e.Property(x => x.TechStack).HasColumnType("text[]");
            e.Property(x => x.SummaryAr).HasMaxLength(600);
            e.Property(x => x.AltText).HasMaxLength(300);
            e.Property(x => x.AltTextAr).HasMaxLength(300);
            e.Property(x => x.AriaLabel).HasMaxLength(200);
            e.Property(x => x.AriaLabelAr).HasMaxLength(200);
            e.Property(x => x.FeaturesEn).HasColumnType("text[]");
            e.Property(x => x.FeaturesAr).HasColumnType("text[]");
            e.Property(x => x.PreviewUrl).HasMaxLength(500);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.Property(x => x.LiveUrl).HasMaxLength(500);
            e.Property(x => x.RepoUrl).HasMaxLength(500);
        });

        modelBuilder.Entity<Skill>(e =>
        {
            e.ToTable("skills");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Category).HasMaxLength(80).IsRequired();
            e.HasIndex(x => new { x.Category, x.SortOrder });
        });

        modelBuilder.Entity<UserAccount>(e =>
        {
            e.ToTable("user_accounts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(180).IsRequired();
            // The unique index is the rule, not a convenience: two rows with one address would be
            // two accounts a password reset could not tell apart.
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(80).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(256);
            e.Property(x => x.Role).HasMaxLength(16).IsRequired();
            e.Property(x => x.GoogleSubject).HasMaxLength(64);
            e.HasIndex(x => x.GoogleSubject).IsUnique().HasFilter("\"GoogleSubject\" IS NOT NULL");
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            // Reuse detection revokes a whole family in one statement, so the family is indexed.
            e.HasIndex(x => x.FamilyId);
            e.Property(x => x.RevokedReason).HasMaxLength(32);
            e.Property(x => x.ReplacedByTokenHash).HasMaxLength(64);
            e.Property(x => x.CreatedByIp).HasMaxLength(64);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmailCode>(e =>
        {
            e.ToTable("email_codes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Purpose).HasMaxLength(32).IsRequired();
            e.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => new { x.UserId, x.Purpose, x.ConsumedAt });
        });

        modelBuilder.Entity<Service>(e =>
        {
            e.ToTable("services");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Title).HasMaxLength(160).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1200).IsRequired();
            e.Property(x => x.Icon).HasMaxLength(60);
            e.Property(x => x.Bullets).HasColumnType("text[]");
        });
    }
}
