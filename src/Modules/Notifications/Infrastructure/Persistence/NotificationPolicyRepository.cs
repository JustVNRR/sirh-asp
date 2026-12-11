using Microsoft.EntityFrameworkCore;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Domain.Entities;

namespace Sirh.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationPolicyRepository(NotificationsDbContext dbContext) : INotificationPolicyRepository
{
    public async Task<IReadOnlyList<NotificationPolicy>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await dbContext.NotificationPolicies
            .OrderBy(p => p.EventType)
            .ToArrayAsync(cancellationToken);

    public async Task<NotificationPolicy?> GetByEventTypeAsync(
        string eventType,
        CancellationToken cancellationToken = default)
    {
        var all = await dbContext.NotificationPolicies.ToListAsync(cancellationToken);
        return all.FirstOrDefault(p => string.Equals(p.EventType, eventType, StringComparison.OrdinalIgnoreCase));
    }

    public async Task AddRangeAsync(
        IEnumerable<NotificationPolicy> policies,
        CancellationToken cancellationToken = default) =>
        await dbContext.NotificationPolicies.AddRangeAsync(policies, cancellationToken);

    public async Task<IReadOnlySet<ReminderDispatchKey>> GetExistingDispatchesAsync(
        IReadOnlyCollection<ReminderDispatchKey> keys,
        CancellationToken cancellationToken = default)
    {
        if (keys.Count == 0)
        {
            return new HashSet<ReminderDispatchKey>();
        }

        var referenceIds = keys.Select(k => k.ReferenceId).Distinct().ToArray();
        var eventTypes = keys.Select(k => k.EventType).Distinct().ToArray();

        var existingRows = await dbContext.ReminderDispatches
            .AsNoTracking()
            .Where(d => referenceIds.Contains(d.ReferenceId) && eventTypes.Contains(d.EventType))
            .Select(d => new
            {
                d.EventType,
                d.ReferenceEntity,
                d.ReferenceId,
                d.ThresholdDays,
                d.TargetDateUtc
            })
            .ToArrayAsync(cancellationToken);

        var keySet = new HashSet<ReminderDispatchKey>(keys);
        var matched = new HashSet<ReminderDispatchKey>();

        foreach (var row in existingRows)
        {
            var candidate = new ReminderDispatchKey(
                row.EventType,
                row.ReferenceEntity,
                row.ReferenceId,
                row.ThresholdDays,
                DateTime.SpecifyKind(row.TargetDateUtc, DateTimeKind.Utc));

            if (keySet.Contains(candidate))
            {
                matched.Add(candidate);
            }
        }

        return matched;
    }

    public async Task AddDispatchesAsync(
        IEnumerable<ReminderDispatch> dispatches,
        CancellationToken cancellationToken = default) =>
        await dbContext.ReminderDispatches.AddRangeAsync(dispatches, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
