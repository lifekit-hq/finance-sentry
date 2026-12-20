namespace FinanceSentry.Modules.Alerts.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Infrastructure.Persistence.Conventions;
using FinanceSentry.Modules.Alerts.Domain;
using Microsoft.EntityFrameworkCore;

public class AlertsDbContext(DbContextOptions<AlertsDbContext> options, ICurrentUser currentUser)
    : OwnerScopedDbContext(options, currentUser)
{
    public DbSet<Alert> Alerts { get; set; } = null!;
    public DbSet<SyncDayRecord> SyncDays { get; set; } = null!;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.HaveGeneratedGuidKeyDefault();
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("alerts");

        var ab = modelBuilder.Entity<Alert>();
        ab.ToTable("alerts");
        ab.HasKey(a => a.Id);
        ab.Property(a => a.UserId).IsRequired();
        ab.Property(a => a.Type).IsRequired().HasMaxLength(30);
        ab.Property(a => a.Severity).IsRequired().HasMaxLength(10);
        ab.Property(a => a.Title).IsRequired().HasMaxLength(200);
        ab.Property(a => a.Message).IsRequired().HasMaxLength(1000);
        ab.Property(a => a.ReferenceLabel).HasMaxLength(200);
        ab.Property(a => a.DedupKey);
        ab.Property(a => a.AppPath).HasMaxLength(500);
        ab.Property(a => a.HealthState).HasMaxLength(32);
        ab.Property(a => a.IsRead).HasDefaultValue(false);
        ab.Property(a => a.IsResolved).HasDefaultValue(false);
        ab.Property(a => a.IsDismissed).HasDefaultValue(false);
        ab.Property(a => a.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        ab.Property(a => a.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        ab.Property(a => a.AcknowledgementDecision).HasMaxLength(10);
        ab.Property(a => a.OccurrenceCount).IsRequired().HasDefaultValue(1);
        ab.Property(a => a.LastOccurredAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

        ab.HasIndex(a => new { a.UserId, a.CreatedAt })
            .HasDatabaseName("idx_alert_user_created")
            .IsDescending(false, true)
            .HasFilter("\"IsDismissed\" = false");

        ab.HasIndex(a => new { a.UserId, a.Type, a.ReferenceId })
            .IsUnique()
            .HasDatabaseName("idx_alert_dedup")
            .HasFilter("\"IsResolved\" = false AND \"IsDismissed\" = false");

        ab.HasIndex(a => a.CreatedAt)
            .HasDatabaseName("idx_alert_purge")
            .HasFilter("\"IsResolved\" = true OR \"IsDismissed\" = true");

        var sd = modelBuilder.Entity<SyncDayRecord>();
        sd.ToTable("sync_days");
        sd.HasKey(d => d.Id);
        sd.Property(d => d.Provider).IsRequired().HasMaxLength(50);
        sd.Property(d => d.Kind).IsRequired().HasMaxLength(50);
        sd.Property(d => d.OwnerActionCode).HasMaxLength(100);
        sd.HasIndex(d => new { d.UserId, d.Provider, d.Kind, d.SubjectId, d.Day })
            .IsUnique()
            .HasDatabaseName("idx_sync_day_subject_day");
    }
}
