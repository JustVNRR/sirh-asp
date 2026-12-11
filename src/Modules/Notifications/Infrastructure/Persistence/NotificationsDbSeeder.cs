using Microsoft.EntityFrameworkCore;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Notifications.Domain.Entities;
using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbSeeder(NotificationsDbContext dbContext)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var existingEventTypes = await dbContext.NotificationPolicies
            .Select(p => p.EventType)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase, cancellationToken);

        var defaults = new NotificationPolicy[]
        {
            new(
                NotificationEventTypes.MedicalVisitReminder,
                NotificationCategory.MedicalVisitReminder,
                "Rappel de visite médicale",
                isEnabled: true,
                inAppEnabled: true,
                emailEnabled: true,
                leadDays: [5],
                notifySubjectEmployee: true,
                targetRoleCodes: [],
                supportsLeadDays: true,
                supportsTargetRoles: true),
            new(
                NotificationEventTypes.RqthExpiryAlert,
                NotificationCategory.DocumentExpiryAlert,
                "Alerte d'expiration attestation RQTH",
                isEnabled: true,
                inAppEnabled: true,
                emailEnabled: true,
                leadDays: [30, 7],
                notifySubjectEmployee: true,
                targetRoleCodes: ["HR"],
                supportsLeadDays: true,
                supportsTargetRoles: true),
            new(
                NotificationEventTypes.ResidentPermitExpiryAlert,
                NotificationCategory.DocumentExpiryAlert,
                "Alerte d'expiration titre de séjour",
                isEnabled: true,
                inAppEnabled: true,
                emailEnabled: true,
                leadDays: [30, 7],
                notifySubjectEmployee: true,
                targetRoleCodes: ["HR"],
                supportsLeadDays: true,
                supportsTargetRoles: true),
            new(
                NotificationEventTypes.RseIdeaStatusChanged,
                NotificationCategory.RseUpdate,
                "Mise à jour d'une idée RSE",
                isEnabled: true,
                inAppEnabled: true,
                emailEnabled: false,
                leadDays: [],
                notifySubjectEmployee: true,
                targetRoleCodes: [],
                supportsLeadDays: false,
                supportsTargetRoles: true)
        };

        var missing = defaults
            .Where(d => !existingEventTypes.Contains(d.EventType))
            .ToArray();

        if (missing.Length > 0)
        {
            await dbContext.NotificationPolicies.AddRangeAsync(missing, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
