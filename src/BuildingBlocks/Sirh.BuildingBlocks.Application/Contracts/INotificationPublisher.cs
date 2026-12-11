namespace Sirh.BuildingBlocks.Application.Contracts;

public static class NotificationCategories
{
    public const string MedicalVisitReminder = "MedicalVisitReminder";
    public const string DocumentExpiryAlert = "DocumentExpiryAlert";
    public const string RseUpdate = "RseUpdate";
    public const string System = "System";
}

public static class NotificationEventTypes
{
    public const string MedicalVisitReminder = "medicalVisitReminder";
    public const string RqthExpiryAlert = "rqthExpiryAlert";
    public const string ResidentPermitExpiryAlert = "residentPermitExpiryAlert";
    public const string RseIdeaStatusChanged = "rseIdeaStatusChanged";
}

public sealed record PublishNotificationItem(
    Guid RecipientEmployeeId,
    string Category,
    string? ReferenceEntity,
    Guid? ReferenceId,
    string Subject,
    string Content,
    string? RecipientEmail = null,
    bool SendEmail = false,
    bool VisibleInApp = true);

public sealed record PublishEventNotificationRequest(
    string EventType,
    Guid? SubjectEmployeeId,
    string? ReferenceEntity,
    Guid? ReferenceId,
    string Subject,
    string Content);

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

    Task<NotificationPublishResult> PublishEventAsync(
        PublishEventNotificationRequest request,
        CancellationToken cancellationToken = default);

    Task<NotificationPublishResult> PublishEventBatchAsync(
        IReadOnlyCollection<PublishEventNotificationRequest> requests,
        CancellationToken cancellationToken = default);
}
