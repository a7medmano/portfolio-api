using Microsoft.EntityFrameworkCore;
using PortfolioApi.Models;

namespace PortfolioApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<Service> Services => Set<Service>();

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
