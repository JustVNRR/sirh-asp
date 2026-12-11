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

            b.HasIndex(n => new { n.RecipientEmployeeId, n.IsRead, n.CreatedAtUtc });
            b.HasIndex(n => new { n.RecipientEmployeeId, n.Category });
            b.HasIndex(n => new { n.EmailStatus, n.EmailAttemptCount, n.CreatedAtUtc });
        });
    }
}
