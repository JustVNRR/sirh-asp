using Microsoft.EntityFrameworkCore;
using Sirh.BuildingBlocks.Application.Pagination;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Domain.Entities;
using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationRepository(NotificationsDbContext dbContext) : INotificationRepository
{
    public Task<Notification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Notifications.FirstOrDefaultAsync(n => n.Id == id, cancellationToken);

    public async Task<PagedResult<Notification>> GetPagedByRecipientAsync(
        Guid recipientEmployeeId,
        bool? isRead,
        NotificationCategory? category,
        PagedRequest pagedRequest,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Notifications
            .AsNoTracking()
            .Where(n => n.RecipientEmployeeId == recipientEmployeeId && n.IsVisibleInApp);

        if (isRead.HasValue)
        {
            query = query.Where(n => n.IsRead == isRead.Value);
        }

        if (category.HasValue)
        {
            query = query.Where(n => n.Category == category.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .Skip(pagedRequest.Skip)
            .Take(pagedRequest.NormalizedPageSize)
            .ToArrayAsync(cancellationToken);

        return PagedResult<Notification>.Create(
            items,
            totalCount,
            pagedRequest.NormalizedPage,
            pagedRequest.NormalizedPageSize);
    }

    public Task<int> GetUnreadCountAsync(Guid recipientEmployeeId, CancellationToken cancellationToken = default) =>
        dbContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.RecipientEmployeeId == recipientEmployeeId && n.IsVisibleInApp && !n.IsRead, cancellationToken);

    public async Task<IReadOnlyList<Notification>> GetEmailsForRetryAsync(
        int maxAttempts,
        int batchSize,
        DateTime stalePendingBeforeUtc,
        CancellationToken cancellationToken = default) =>
        await dbContext.Notifications
            .Where(n =>
                n.RecipientEmail != null &&
                n.EmailAttemptCount < maxAttempts &&
                (n.EmailStatus == NotificationEmailStatus.Failed ||
                 (n.EmailStatus == NotificationEmailStatus.Pending && n.CreatedAtUtc <= stalePendingBeforeUtc)))
            .OrderBy(n => n.CreatedAtUtc)
            .Take(batchSize)
            .ToArrayAsync(cancellationToken);

    public async Task MarkAllAsReadAsync(
        Guid recipientEmployeeId,
        DateTime readAtUtc,
        CancellationToken cancellationToken = default)
    {
        var normalizedUtc = readAtUtc.Kind switch
        {
            DateTimeKind.Utc => readAtUtc,
            DateTimeKind.Local => readAtUtc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(readAtUtc, DateTimeKind.Utc)
        };

        if (dbContext.Database.IsRelational())
        {
            await dbContext.Notifications
                .Where(n => n.RecipientEmployeeId == recipientEmployeeId && n.IsVisibleInApp && !n.IsRead)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(n => n.IsRead, true)
                        .SetProperty(n => n.ReadAtUtc, normalizedUtc)
                        .SetProperty(n => n.UpdatedAtUtc, normalizedUtc),
                    cancellationToken);
            return;
        }

        var unread = await dbContext.Notifications
            .Where(n => n.RecipientEmployeeId == recipientEmployeeId && n.IsVisibleInApp && !n.IsRead)
            .ToArrayAsync(cancellationToken);

        foreach (var item in unread)
        {
            item.MarkAsRead(normalizedUtc);
        }
    }

    public async Task AddAsync(Notification notification, CancellationToken cancellationToken = default) =>
        await dbContext.Notifications.AddAsync(notification, cancellationToken);

    public async Task AddRangeAsync(IEnumerable<Notification> notifications, CancellationToken cancellationToken = default) =>
        await dbContext.Notifications.AddRangeAsync(notifications, cancellationToken);

    public void Remove(Notification notification) => dbContext.Notifications.Remove(notification);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
