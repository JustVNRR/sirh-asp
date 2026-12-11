using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Domain.Entities;

namespace Sirh.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationPolicyLookupService(
    INotificationPolicyRepository policyRepository) : INotificationPolicyLookup
{
    public async Task<NotificationPolicySnapshot?> GetPolicyAsync(
        string eventType,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(eventType))
        {
            return null;
        }

        var policy = await policyRepository.GetByEventTypeAsync(eventType.Trim(), cancellationToken);
        if (policy is null)
        {
            return null;
        }

        return new NotificationPolicySnapshot(
            policy.EventType,
            policy.IsEnabled,
            policy.InAppEnabled,
            policy.EmailEnabled,
            policy.GetLeadDays(),
            policy.NotifySubjectEmployee,
            policy.GetTargetRoleCodes());
    }

    public Task<IReadOnlySet<ReminderDispatchKey>> GetExistingDispatchesAsync(
        IReadOnlyCollection<ReminderDispatchKey> keys,
        CancellationToken cancellationToken = default) =>
        policyRepository.GetExistingDispatchesAsync(keys, cancellationToken);

    public async Task RecordDispatchesAsync(
        IReadOnlyCollection<ReminderDispatchKey> keys,
        DateTime dispatchedAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (keys.Count == 0)
        {
            return;
        }

        var existing = await policyRepository.GetExistingDispatchesAsync(keys, cancellationToken);
        var toAdd = keys
            .Distinct()
            .Where(k => !existing.Contains(k))
            .Select(k => new ReminderDispatch(
                k.EventType,
                k.ReferenceEntity,
                k.ReferenceId,
                k.ThresholdDays,
                k.TargetDateUtc,
                dispatchedAtUtc))
            .ToArray();

        if (toAdd.Length == 0)
        {
            return;
        }

        await policyRepository.AddDispatchesAsync(toAdd, cancellationToken);
        await policyRepository.SaveChangesAsync(cancellationToken);
    }
}
