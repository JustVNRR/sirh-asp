using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Domain.Entities;

namespace Sirh.Modules.Notifications.Application.Services;

internal static class NotificationMapper
{
    public static NotificationDto ToDto(Notification notification) =>
        new(
            notification.Id,
            notification.RecipientEmployeeId,
            notification.Category,
            notification.ReferenceEntity,
            notification.ReferenceId,
            notification.Subject,
            notification.Content,
            notification.IsRead,
            notification.ReadAtUtc,
            notification.EmailSent,
            notification.CreatedAtUtc);
}
