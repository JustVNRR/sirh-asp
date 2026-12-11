using Microsoft.EntityFrameworkCore;
using Sirh.BuildingBlocks.Application.Contracts;

namespace Sirh.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationLookupService(NotificationsDbContext dbContext) : INotificationLookup
{
    public Task<int> GetUnreadCountAsync(Guid recipientEmployeeId, CancellationToken cancellationToken = default) =>
        dbContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.RecipientEmployeeId == recipientEmployeeId && n.IsVisibleInApp && !n.IsRead, cancellationToken);
}
