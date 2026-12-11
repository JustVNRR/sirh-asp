namespace Sirh.Modules.Notifications.Application.Options;

public sealed class NotificationRealtimeOptions
{
    public const string SectionName = "Notifications:Realtime";

    public int HeartbeatIntervalSeconds { get; set; } = 25;
}
