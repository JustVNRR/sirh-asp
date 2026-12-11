using System.Threading.Channels;
using Sirh.Modules.Notifications.Application.DTOs;

namespace Sirh.Modules.Notifications.Application.Abstractions;

public sealed record NotificationRealtimeEvent(
    string EventType,
    string? EventId,
    object Payload);

public interface INotificationSubscription : IDisposable
{
    ChannelReader<NotificationRealtimeEvent> Reader { get; }
}

public interface INotificationRealtimeBroker
{
    INotificationSubscription Subscribe(Guid employeeId);

    ValueTask PublishNotificationAsync(
        Guid employeeId,
        NotificationDto notification,
        CancellationToken cancellationToken = default);

    ValueTask PublishUnreadCountAsync(
        Guid employeeId,
        int unreadCount,
        CancellationToken cancellationToken = default);
}
