namespace Sirh.BuildingBlocks.Application.Contracts;

public static class NotificationCategories
{
    public const string MedicalVisitReminder = "MedicalVisitReminder";
    public const string DocumentExpiryAlert = "DocumentExpiryAlert";
    public const string RseUpdate = "RseUpdate";
    public const string System = "System";
}

public sealed record PublishNotificationItem(
    Guid RecipientEmployeeId,
    string Category,
    string? ReferenceEntity,
    Guid? ReferenceId,
    string Subject,
    string Content,
    string? RecipientEmail = null,
    bool SendEmail = false);

public sealed record NotificationPublishResult(
    int NotificationsCreated,
    int EmailsSent);

public interface INotificationPublisher
{
    Task<NotificationPublishResult> PublishAsync(
        PublishNotificationItem item,
        CancellationToken cancellationToken = default);

    Task<NotificationPublishResult> PublishBatchAsync(
        IReadOnlyCollection<PublishNotificationItem> items,
        CancellationToken cancellationToken = default);
}
