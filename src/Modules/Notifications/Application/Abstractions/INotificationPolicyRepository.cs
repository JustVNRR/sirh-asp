using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Notifications.Domain.Entities;

namespace Sirh.Modules.Notifications.Application.Abstractions;

public interface INotificationPolicyRepository
{
    Task<IReadOnlyList<NotificationPolicy>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<NotificationPolicy?> GetByEventTypeAsync(string eventType, CancellationToken cancellationToken = default);

    Task AddRangeAsync(IEnumerable<NotificationPolicy> policies, CancellationToken cancellationToken = default);

    Task<IReadOnlySet<ReminderDispatchKey>> GetExistingDispatchesAsync(
        IReadOnlyCollection<ReminderDispatchKey> keys,
        CancellationToken cancellationToken = default);

    Task AddDispatchesAsync(
        IEnumerable<ReminderDispatch> dispatches,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
