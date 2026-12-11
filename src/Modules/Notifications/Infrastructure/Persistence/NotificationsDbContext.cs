using Microsoft.EntityFrameworkCore;
using Sirh.Modules.Notifications.Domain.Entities;

namespace Sirh.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext : DbContext
{
    public const string Schema = "notifications";

    public NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : base(options)
    {
    }

    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPolicy> NotificationPolicies => Set<NotificationPolicy>();
    public DbSet<ReminderDispatch> ReminderDispatches => Set<ReminderDispatch>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);

        var isInMemory = string.Equals(
            Database.ProviderName,
            "Microsoft.EntityFrameworkCore.InMemory",
            StringComparison.Ordinal);

        modelBuilder.Entity<Notification>(b =>
        {
            b.ToTable("notifications");
            b.HasKey(n => n.Id);

            b.Property(n => n.Category)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            b.Property(n => n.ReferenceEntity).HasMaxLength(64);
            b.Property(n => n.Subject).HasMaxLength(200).IsRequired();
            b.Property(n => n.Content).HasMaxLength(2000).IsRequired();
            b.Property(n => n.IsVisibleInApp).HasDefaultValue(true).IsRequired();
            b.Property(n => n.RecipientEmail).HasMaxLength(256);
            b.Property(n => n.EmailStatus)
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();
            b.Property(n => n.EmailLastError).HasMaxLength(500);
            b.Property(n => n.CreatedBy).HasMaxLength(256);
            b.Property(n => n.UpdatedBy).HasMaxLength(256);

            if (!isInMemory)
            {
                b.Property(n => n.RowVersion).IsRowVersion();
            }

            b.HasIndex(n => new { n.RecipientEmployeeId, n.IsVisibleInApp, n.IsRead, n.CreatedAtUtc });
            b.HasIndex(n => new { n.RecipientEmployeeId, n.Category });
            b.HasIndex(n => new { n.EmailStatus, n.EmailAttemptCount, n.CreatedAtUtc });
        });

        modelBuilder.Entity<NotificationPolicy>(b =>
        {
            b.ToTable("notification_policies");
            b.HasKey(p => p.Id);

            b.Property(p => p.EventType).HasMaxLength(64).IsRequired();
            b.Property(p => p.Category)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            b.Property(p => p.DisplayName).HasMaxLength(150).IsRequired();
            b.Property(p => p.LeadDaysCsv).HasMaxLength(200).IsRequired();
            b.Property(p => p.TargetRoleCodesCsv).HasMaxLength(300).IsRequired();
            b.Property(p => p.CreatedBy).HasMaxLength(256);
            b.Property(p => p.UpdatedBy).HasMaxLength(256);

            if (!isInMemory)
            {
                b.Property(p => p.RowVersion).IsRowVersion();
            }

            b.HasIndex(p => p.EventType).IsUnique();
        });

        modelBuilder.Entity<ReminderDispatch>(b =>
        {
            b.ToTable("reminder_dispatches");
            b.HasKey(d => d.Id);

            b.Property(d => d.EventType).HasMaxLength(64).IsRequired();
            b.Property(d => d.ReferenceEntity).HasMaxLength(64).IsRequired();

            b.HasIndex(d => new { d.EventType, d.ReferenceEntity, d.ReferenceId, d.ThresholdDays, d.TargetDateUtc })
                .IsUnique();
        });
    }
}
