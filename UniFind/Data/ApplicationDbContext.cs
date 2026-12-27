using Microsoft.EntityFrameworkCore;
using UniFind.Models.Entities;

namespace UniFind.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<User> Users { get; set; } = null!;
    public DbSet<Category> Categories { get; set; } = null!;
    public DbSet<CampusLocation> CampusLocations { get; set; } = null!;
    public DbSet<ItemReport> ItemReports { get; set; } = null!;
    public DbSet<VerificationChallenge> VerificationChallenges { get; set; } = null!;
    public DbSet<MatchSuggestion> MatchSuggestions { get; set; } = null!;
    public DbSet<ChatThread> ChatThreads { get; set; } = null!;
    public DbSet<ChatMessage> ChatMessages { get; set; } = null!;
    public DbSet<AuditLog> AuditLogs { get; set; } = null!;

    public DbSet<PendingCode> PendingCodes { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.Property(x => x.UniversityEmail).HasMaxLength(120);
            e.HasIndex(x => x.UniversityEmail).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(100);
            e.Property(x => x.CollegeName).HasMaxLength(100);
            e.Property(x => x.Role).HasMaxLength(20);
            e.Property(x => x.ImagePath).HasMaxLength(200);
        });

        b.Entity<Category>(e => e.Property(x => x.NameAr).HasMaxLength(60));
        b.Entity<CampusLocation>(e => e.Property(x => x.NameAr).HasMaxLength(80));

        b.Entity<ItemReport>(e =>
        {
            e.Property(x => x.ReferenceCode).HasMaxLength(20);
            e.HasIndex(x => x.ReferenceCode).IsUnique();
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.ImagePath).HasMaxLength(200);
            e.Property(x => x.FlagReason).HasMaxLength(200);
            e.HasIndex(x => new { x.Status, x.Type, x.CreatedAt });
            e.HasIndex(x => new { x.Type, x.CategoryId, x.Status, x.ReporterId });
            e.HasOne(x => x.Reporter).WithMany().HasForeignKey(x => x.ReporterId);
            e.HasOne(x => x.VerificationChallenge).WithOne(x => x.ItemReport)
             .HasForeignKey<VerificationChallenge>(x => x.ItemReportId);
        });

        b.Entity<VerificationChallenge>(e =>
        {
            e.Property(x => x.QuestionText).HasMaxLength(200);
            e.Property(x => x.AnswerHash).HasMaxLength(200);
        });

        b.Entity<MatchSuggestion>(e =>
        {
            e.HasOne(x => x.LostReport).WithMany().HasForeignKey(x => x.LostReportId);
            e.HasOne(x => x.FoundReport).WithMany().HasForeignKey(x => x.FoundReportId);
            e.HasIndex(x => new { x.LostReportId, x.FoundReportId }).IsUnique();
            e.HasIndex(x => new { x.LostReportId, x.IsDismissed, x.Score });
            e.HasIndex(x => new { x.FoundReportId, x.IsDismissed });
        });

        b.Entity<ChatThread>(e =>
        {
            e.HasOne(x => x.MatchSuggestion).WithMany().HasForeignKey(x => x.MatchSuggestionId);
            e.HasIndex(x => x.MatchSuggestionId).IsUnique();
            e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId);
            e.HasOne(x => x.Finder).WithMany().HasForeignKey(x => x.FinderId);
        });

        b.Entity<ChatMessage>(e =>
        {
            e.Property(x => x.Body).HasMaxLength(1000);
            e.HasIndex(x => x.MessageId).IsUnique();
            e.HasIndex(x => new { x.ThreadId, x.SentAt });
            e.HasIndex(x => new { x.ThreadId, x.ReadAt, x.SenderId });
            e.HasOne(x => x.Thread).WithMany(t => t.Messages).HasForeignKey(x => x.ThreadId);
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId);
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(80);
            e.Property(x => x.TargetEntity).HasMaxLength(60);
            e.Property(x => x.TargetId).HasMaxLength(60);
            e.Property(x => x.Details).HasMaxLength(500);
            e.HasOne(x => x.AdminUser).WithMany().HasForeignKey(x => x.AdminUserId);
        });

        b.Entity<PendingCode>(e =>
        {
            e.Property(x => x.Purpose).HasMaxLength(16);
            e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.CodeHash).HasMaxLength(64);
            e.HasIndex(x => new { x.Email, x.Purpose, x.HourBucket, x.Slot }).IsUnique();
            e.HasIndex(x => x.ExpiresAt);
        });

        foreach (var fk in b.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;
    }
}
