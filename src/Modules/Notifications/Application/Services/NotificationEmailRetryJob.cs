using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Application.Options;

namespace Sirh.Modules.Notifications.Application.Services;

public sealed class NotificationEmailRetryJob(
    INotificationRepository notificationRepository,
    IEmailService emailService,
    IDateTimeProvider dateTimeProvider,
    IOptions<NotificationEmailRetryOptions> options,
    ILogger<NotificationEmailRetryJob> logger) : INotificationEmailRetryJob
{
    public async Task<EmailRetryRunSummary> RunAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var maxAttempts = Math.Max(1, settings.MaxAttempts);
        var batchSize = Math.Max(1, settings.BatchSize);
        var stalePendingBeforeUtc = dateTimeProvider.UtcNow.AddMinutes(-2);

        var pendingOrFailed = await notificationRepository.GetEmailsForRetryAsync(
            maxAttempts,
            batchSize,
            stalePendingBeforeUtc,
            cancellationToken);

        if (pendingOrFailed.Count == 0)
        {
            return new EmailRetryRunSummary(0, 0, 0);
        }

        var succeeded = 0;
        var failed = 0;

        foreach (var notification in pendingOrFailed)
        {
            if (await NotificationEmailDispatcher.TryDispatchAsync(
                    notification,
                    emailService,
                    dateTimeProvider,
                    logger,
                    cancellationToken))
            {
                succeeded++;
            }
            else
            {
                failed++;
            }
        }

        await notificationRepository.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Notification email retry run completed: {Processed} processed, {Succeeded} succeeded, {Failed} failed.",
            pendingOrFailed.Count,
            succeeded,
            failed);

        return new EmailRetryRunSummary(pendingOrFailed.Count, succeeded, failed);
    }
}
