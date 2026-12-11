using Sirh.BuildingBlocks.Application.Pagination;
using Sirh.Modules.Notifications.Domain.Entities;
using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Application.Abstractions;

public interface INotificationRepository
{
    Task<Notification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PagedResult<Notification>> GetPagedByRecipientAsync(
        Guid recipientEmployeeId,
        bool? isRead,
        NotificationCategory? category,
        PagedRequest pagedRequest,
        CancellationToken cancellationToken = default);

    Task<int> GetUnreadCountAsync(Guid recipientEmployeeId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Notification>> GetEmailsForRetryAsync(
        int maxAttempts,
        int batchSize,
        DateTime stalePendingBeforeUtc,
        CancellationToken cancellationToken = default);

    Task MarkAllAsReadAsync(Guid recipientEmployeeId, DateTime readAtUtc, CancellationToken cancellationToken = default);

    Task AddAsync(Notification notification, CancellationToken cancellationToken = default);

    Task AddRangeAsync(IEnumerable<Notification> notifications, CancellationToken cancellationToken = default);

    void Remove(Notification notification);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
