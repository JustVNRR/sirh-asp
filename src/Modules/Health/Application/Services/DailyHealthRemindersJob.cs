using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Health.Application.Abstractions;
using Sirh.Modules.Health.Application.DTOs;
using Sirh.Modules.Health.Application.Options;
using Sirh.Modules.Health.Domain.Entities;

namespace Sirh.Modules.Health.Application.Services;

public sealed class DailyHealthRemindersJob(
    IMedicalVisitRepository visitRepository,
    IHumanResourcesLookup humanResourcesLookup,
    IIdentityUserProvisioningService identityLookup,
    INotificationPublisher notificationPublisher,
    IDateTimeProvider dateTimeProvider,
    IOptions<HealthRemindersOptions> options,
    ILogger<DailyHealthRemindersJob> logger) : IDailyHealthRemindersJob
{
    private const int MedicalVisitLeadDays = 5;
    private const int DocumentExpiryMaxDays = 30;
    private const int DocumentExpiryUrgentDays = 7;

    public async Task<ReminderRunSummary> RunAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = dateTimeProvider.UtcNow;
        var todayUtc = dateTimeProvider.TodayUtc;
        var timeZone = HealthRemindersOptions.ResolveTimeZone(options.Value.TimeZoneId);

        var notificationsToPublish = new List<PublishNotificationItem>();
        var visitsToMark = new List<MedicalVisit>();
        var documentsToMark = new List<(Guid DocumentId, string DocumentType, int ThresholdDays)>();

        var alerts30Sent = 0;
        var alerts7Sent = 0;

        // 1. Future medical visits in the next 5 days (never past visits)
        var dueVisits = await visitRepository.GetVisitsDueForReminderAsync(
            nowUtc,
            nowUtc.AddDays(MedicalVisitLeadDays),
            cancellationToken);

        if (dueVisits.Count > 0)
        {
            var employeeIds = dueVisits.Select(v => v.EmployeeId).Distinct().ToArray();
            var contacts = await humanResourcesLookup.GetEmployeeContactsByIdsAsync(employeeIds, cancellationToken);

            foreach (var visit in dueVisits)
            {
                if (!contacts.TryGetValue(visit.EmployeeId, out var contact) || !contact.IsActive)
                {
                    continue;
                }

                var localVisitTime = TimeZoneInfo.ConvertTimeFromUtc(visit.VisitDateTimeUtc, timeZone);
                var dateLabel = localVisitTime.ToString("dd/MM/yyyy 'à' HH:mm", CultureInfo.InvariantCulture);
                var centerPart = string.IsNullOrWhiteSpace(visit.MedicalCenter)
                    ? string.Empty
                    : $" au centre « {visit.MedicalCenter} »";

                var subject = $"Rappel : visite médicale prévue le {localVisitTime:dd/MM/yyyy}";
                var content = $"Bonjour {contact.FirstName}, votre visite médicale ({visit.VisitType}) est planifiée le {dateLabel}{centerPart}.";

                notificationsToPublish.Add(new PublishNotificationItem(
                    contact.EmployeeId,
                    NotificationCategories.MedicalVisitReminder,
                    "MedicalVisit",
                    visit.Id,
                    subject,
                    content,
                    contact.Email,
                    SendEmail: true));

                visitsToMark.Add(visit);
            }
        }

        // 2. RQTH & ResidentPermit expiry alerts (<= 30 days and <= 7 days)
        var expiringDocs = await humanResourcesLookup.GetExpiringDocumentsAsync(
            todayUtc,
            DocumentExpiryMaxDays,
            cancellationToken);

        if (expiringDocs.Count > 0)
        {
            var hrUserIds = await identityLookup.GetUserIdsByRoleAsync("HR", cancellationToken);
            var hrContacts = hrUserIds.Count > 0
                ? await humanResourcesLookup.GetActiveEmployeesByUserIdsAsync(hrUserIds, cancellationToken)
                : [];

            foreach (var doc in expiringDocs)
            {
                var daysRemaining = doc.ExpiryDate.DayNumber - todayUtc.DayNumber;
                int threshold;

                if (daysRemaining <= DocumentExpiryUrgentDays && doc.ExpiryReminder7SentAtUtc is null)
                {
                    threshold = DocumentExpiryUrgentDays;
                }
                else if (daysRemaining <= DocumentExpiryMaxDays && doc.ExpiryReminder30SentAtUtc is null)
                {
                    threshold = DocumentExpiryMaxDays;
                }
                else
                {
                    continue;
                }

                var isPermit = string.Equals(doc.DocumentType, "ResidentPermit", StringComparison.OrdinalIgnoreCase);
                var referenceSuffix = string.IsNullOrWhiteSpace(doc.ReferenceNumber)
                    ? string.Empty
                    : $" n° {doc.ReferenceNumber}";
                var docLabel = isPermit
                    ? $"Titre de séjour{referenceSuffix}"
                    : "Attestation RQTH";

                var subject = $"Alerte échéance ({threshold}j) : {docLabel} expire le {doc.ExpiryDate:dd/MM/yyyy}";
                var content = $"{docLabel} de {doc.EmployeeFirstName} {doc.EmployeeLastName} expire le {doc.ExpiryDate:dd/MM/yyyy} (J-{Math.Max(0, daysRemaining)}). Merci d'engager le renouvellement.";

                var recipients = new Dictionary<Guid, EmployeeContactDto>
                {
                    [doc.EmployeeId] = new(
                        doc.EmployeeId,
                        Guid.Empty,
                        doc.EmployeeFirstName,
                        doc.EmployeeLastName,
                        doc.EmployeeEmail,
                        true)
                };

                foreach (var hr in hrContacts)
                {
                    recipients.TryAdd(hr.EmployeeId, hr);
                }

                foreach (var recipient in recipients.Values)
                {
                    notificationsToPublish.Add(new PublishNotificationItem(
                        recipient.EmployeeId,
                        NotificationCategories.DocumentExpiryAlert,
                        doc.DocumentType,
                        doc.DocumentId,
                        subject,
                        content,
                        recipient.Email,
                        SendEmail: true));
                }

                documentsToMark.Add((doc.DocumentId, doc.DocumentType, threshold));

                if (threshold == DocumentExpiryUrgentDays)
                {
                    alerts7Sent++;
                }
                else
                {
                    alerts30Sent++;
                }
            }
        }

        // Persist notifications before marking source entities as reminded so no reminder is lost on failure.
        var publishResult = await notificationPublisher.PublishBatchAsync(notificationsToPublish, cancellationToken);

        if (visitsToMark.Count > 0)
        {
            foreach (var visit in visitsToMark)
            {
                visit.MarkReminderSent(nowUtc);
            }

            await visitRepository.SaveChangesAsync(cancellationToken);
        }

        foreach (var (documentId, documentType, thresholdDays) in documentsToMark)
        {
            await humanResourcesLookup.MarkDocumentExpiryReminderSentAsync(
                documentId,
                documentType,
                thresholdDays,
                nowUtc,
                cancellationToken);
        }

        logger.LogInformation(
            "Daily health reminders completed: {VisitRemindersCount} visits, {Alerts30Sent} 30d docs, {Alerts7Sent} 7d docs, {NotificationsCount} notifications, {DispatchedMessagesCount} messages.",
            visitsToMark.Count,
            alerts30Sent,
            alerts7Sent,
            publishResult.NotificationsCreated,
            publishResult.EmailsSent);

        return new ReminderRunSummary(
            visitsToMark.Count,
            alerts30Sent,
            alerts7Sent,
            publishResult.NotificationsCreated,
            publishResult.EmailsSent);
    }
}
