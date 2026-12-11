using Microsoft.Extensions.Logging;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Domain.Entities;
using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Application.Services;

public sealed class NotificationPublisher(
    INotificationRepository notificationRepository,
    IEmailService emailService,
    IDateTimeProvider dateTimeProvider,
    ILogger<NotificationPublisher> logger) : INotificationPublisher
{
    public Task<NotificationPublishResult> PublishAsync(
        PublishNotificationItem item,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        return PublishBatchAsync([item], cancellationToken);
    }

    public async Task<NotificationPublishResult> PublishBatchAsync(
        IReadOnlyCollection<PublishNotificationItem> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count == 0)
        {
            return new NotificationPublishResult(0, 0);
        }

        var notifications = new List<Notification>(items.Count);
        foreach (var item in items)
        {
            if (!Enum.TryParse<NotificationCategory>(item.Category, ignoreCase: true, out var category) ||
                !Enum.IsDefined(category))
            {
                throw new ArgumentException($"Unknown notification category '{item.Category}'.", nameof(items));
            }

            notifications.Add(new Notification(
                item.RecipientEmployeeId,
                category,
                item.ReferenceEntity,
                item.ReferenceId,
                item.Subject,
                item.Content,
                item.RecipientEmail,
                item.SendEmail));
        }

        // Persist notifications before attempting SMTP delivery so in-app alerts are never lost
        // and failed emails remain eligible for background retry.
        await notificationRepository.AddRangeAsync(notifications, cancellationToken);
        await notificationRepository.SaveChangesAsync(cancellationToken);

        var emailsSent = 0;
        var emailAttemptsMade = false;

        foreach (var notification in notifications.Where(n => n.EmailStatus == NotificationEmailStatus.Pending))
        {
            emailAttemptsMade = true;
            if (await NotificationEmailDispatcher.TryDispatchAsync(
                    notification,
                    emailService,
                    dateTimeProvider,
                    logger,
                    cancellationToken))
            {
                emailsSent++;
            }
        }

        if (emailAttemptsMade)
        {
            await notificationRepository.SaveChangesAsync(cancellationToken);
        }

        return new NotificationPublishResult(notifications.Count, emailsSent);
    }
}
