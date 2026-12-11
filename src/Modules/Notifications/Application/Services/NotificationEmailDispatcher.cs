using System.Net;
using Microsoft.Extensions.Logging;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.Modules.Notifications.Domain.Entities;

namespace Sirh.Modules.Notifications.Application.Services;

internal static class NotificationEmailDispatcher
{
    public static async Task<bool> TryDispatchAsync(
        Notification notification,
        IEmailService emailService,
        IDateTimeProvider dateTimeProvider,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(notification.RecipientEmail))
        {
            return false;
        }

        try
        {
            var htmlBody = $"<p>{WebUtility.HtmlEncode(notification.Content)}</p>";
            await emailService.SendAsync(
                new EmailMessage(notification.RecipientEmail, notification.Subject, htmlBody, notification.Content),
                cancellationToken);
            notification.MarkEmailSent(dateTimeProvider.UtcNow);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Failed to deliver email for notification {NotificationId}.",
                notification.Id);
            notification.MarkEmailFailed(ex.Message);
            return false;
        }
    }
}
