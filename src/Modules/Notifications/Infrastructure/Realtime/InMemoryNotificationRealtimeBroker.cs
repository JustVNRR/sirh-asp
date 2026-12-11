using System.Threading.Channels;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.DTOs;

namespace Sirh.Modules.Notifications.Infrastructure.Realtime;

public sealed class InMemoryNotificationRealtimeBroker : INotificationRealtimeBroker
{
    private const int ChannelCapacity = 128;

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, Dictionary<Guid, Channel<NotificationRealtimeEvent>>> _subscriptions = [];

    public INotificationSubscription Subscribe(Guid employeeId)
    {
        var subscriptionId = Guid.NewGuid();
        var channel = Channel.CreateBounded<NotificationRealtimeEvent>(new BoundedChannelOptions(ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(employeeId, out var employeeChannels))
            {
                employeeChannels = [];
                _subscriptions[employeeId] = employeeChannels;
            }

            employeeChannels[subscriptionId] = channel;
        }

        return new Subscription(this, employeeId, subscriptionId, channel);
    }

    public ValueTask PublishNotificationAsync(
        Guid employeeId,
        NotificationDto notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var evt = new NotificationRealtimeEvent("notification", notification.Id.ToString("D"), notification);
        Publish(employeeId, evt);
        return ValueTask.CompletedTask;
    }

    public ValueTask PublishUnreadCountAsync(
        Guid employeeId,
        int unreadCount,
        CancellationToken cancellationToken = default)
    {
        var evt = new NotificationRealtimeEvent("unread-count", null, new UnreadCountDto(unreadCount));
        Publish(employeeId, evt);
        return ValueTask.CompletedTask;
    }

    private void Publish(Guid employeeId, NotificationRealtimeEvent realtimeEvent)
    {
        Channel<NotificationRealtimeEvent>[] targets;
        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(employeeId, out var employeeChannels) || employeeChannels.Count == 0)
            {
                return;
            }

            targets = [.. employeeChannels.Values];
        }

        foreach (var channel in targets)
        {
            channel.Writer.TryWrite(realtimeEvent);
        }
    }

    private void Unsubscribe(Guid employeeId, Guid subscriptionId, Channel<NotificationRealtimeEvent> channel)
    {
        lock (_gate)
        {
            if (_subscriptions.TryGetValue(employeeId, out var employeeChannels))
            {
                employeeChannels.Remove(subscriptionId);
                if (employeeChannels.Count == 0)
                {
                    _subscriptions.Remove(employeeId);
                }
            }
        }

        channel.Writer.TryComplete();
    }

    private sealed class Subscription(
        InMemoryNotificationRealtimeBroker broker,
        Guid employeeId,
        Guid subscriptionId,
        Channel<NotificationRealtimeEvent> channel) : INotificationSubscription
    {
        private int _disposed;

        public ChannelReader<NotificationRealtimeEvent> Reader => channel.Reader;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            broker.Unsubscribe(employeeId, subscriptionId, channel);
        }
    }
}
