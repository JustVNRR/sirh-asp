using Shouldly;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Domain.Enums;
using Sirh.Modules.Notifications.Infrastructure.Realtime;
using Xunit;

namespace Sirh.UnitTests.Notifications;

public sealed class NotificationRealtimeBrokerTests
{
    [Fact]
    public async Task Broker_Should_FanOut_To_All_Subscriptions_Of_Target_Employee_Only()
    {
        var broker = new InMemoryNotificationRealtimeBroker();
        var empA = Guid.CreateVersion7();
        var empB = Guid.CreateVersion7();

        using var subA1 = broker.Subscribe(empA);
        using var subA2 = broker.Subscribe(empA);
        using var subB = broker.Subscribe(empB);

        var dto = new NotificationDto(
            Guid.CreateVersion7(),
            empA,
            NotificationCategory.RseUpdate,
            "RseIdea",
            Guid.CreateVersion7(),
            "Idée traitée",
            "Contenu",
            IsRead: false,
            ReadAtUtc: null,
            EmailSent: false,
            CreatedAtUtc: DateTime.UtcNow);

        await broker.PublishNotificationAsync(empA, dto);
        await broker.PublishUnreadCountAsync(empA, 3);

        subA1.Reader.TryRead(out var a1First).ShouldBeTrue();
        a1First.ShouldNotBeNull();
        a1First.EventType.ShouldBe("notification");
        a1First.EventId.ShouldBe(dto.Id.ToString("D"));

        subA2.Reader.TryRead(out var a2First).ShouldBeTrue();
        a2First.ShouldNotBeNull();
        a2First.EventType.ShouldBe("notification");

        subA1.Reader.TryRead(out var a1Second).ShouldBeTrue();
        a1Second.ShouldNotBeNull();
        a1Second.EventType.ShouldBe("unread-count");
        ((UnreadCountDto)a1Second.Payload).UnreadCount.ShouldBe(3);

        subB.Reader.TryRead(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Dispose_Should_Complete_Reader_And_Stop_Future_Deliveries()
    {
        var broker = new InMemoryNotificationRealtimeBroker();
        var emp = Guid.CreateVersion7();

        var sub = broker.Subscribe(emp);
        sub.Dispose();

        await broker.PublishUnreadCountAsync(emp, 1);

        var hasMore = await sub.Reader.WaitToReadAsync();
        hasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task Broker_Should_Drop_Oldest_When_Subscriber_Buffer_Is_Full()
    {
        var broker = new InMemoryNotificationRealtimeBroker();
        var emp = Guid.CreateVersion7();
        using var sub = broker.Subscribe(emp);

        for (var i = 1; i <= 150; i++)
        {
            await broker.PublishUnreadCountAsync(emp, i);
        }

        var received = new List<int>();
        while (sub.Reader.TryRead(out var evt))
        {
            received.Add(((UnreadCountDto)evt.Payload).UnreadCount);
        }

        received.Count.ShouldBe(128);
        received[^1].ShouldBe(150);
    }
}
