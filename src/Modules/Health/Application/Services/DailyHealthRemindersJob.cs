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
    INotificationPublisher notificationPublisher,
    INotificationPolicyLookup policyLookup,
    IDateTimeProvider dateTimeProvider,
    IOptions<HealthRemindersOptions> options,
    ILogger<DailyHealthRemindersJob> logger) : IDailyHealthRemindersJob
{
    public async Task<ReminderRunSummary> RunAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = dateTimeProvider.UtcNow;
        var todayUtc = dateTimeProvider.TodayUtc;
        var timeZone = HealthRemindersOptions.ResolveTimeZone(options.Value.TimeZoneId);

        var visitPolicy = await policyLookup.GetPolicyAsync(NotificationEventTypes.MedicalVisitReminder, cancellationToken);
        var rqthPolicy = await policyLookup.GetPolicyAsync(NotificationEventTypes.RqthExpiryAlert, cancellationToken);
        var permitPolicy = await policyLookup.GetPolicyAsync(NotificationEventTypes.ResidentPermitExpiryAlert, cancellationToken);

        var visitCandidates = new List<(MedicalVisit Visit, int Threshold, ReminderDispatchKey Key)>();
        var docCandidates = new List<(ExpiringDocumentAlertDto Doc, NotificationPolicySnapshot Policy, int DaysRemaining, int Threshold, ReminderDispatchKey Key)>();

        if (IsPolicyActive(visitPolicy))
        {
            var maxVisitDays = visitPolicy!.LeadDays.Max();
            var upcomingVisits = await visitRepository.GetUpcomingOpenVisitsAsync(
                nowUtc,
                nowUtc.AddDays(maxVisitDays),
                cancellationToken);

            foreach (var visit in upcomingVisits)
            {
                var totalDays = (visit.VisitDateTimeUtc - nowUtc).TotalDays;
                var matchingThresholds = visitPolicy.LeadDays.Where(d => totalDays <= d).ToArray();
                if (matchingThresholds.Length == 0)
                {
                    continue;
                }

                var threshold = matchingThresholds.Min();
                var key = new ReminderDispatchKey(
                    NotificationEventTypes.MedicalVisitReminder,
                    "MedicalVisit",
                    visit.Id,
                    threshold,
                    visit.VisitDateTimeUtc);

                visitCandidates.Add((visit, threshold, key));
            }
        }

        var maxDocDays = new[]
        {
            IsPolicyActive(rqthPolicy) ? rqthPolicy!.LeadDays.Max() : 0,
            IsPolicyActive(permitPolicy) ? permitPolicy!.LeadDays.Max() : 0
        }.Max();

        if (maxDocDays > 0)
        {
            var expiringDocs = await humanResourcesLookup.GetExpiringDocumentsAsync(
                todayUtc,
                maxDocDays,
                cancellationToken);

            foreach (var doc in expiringDocs)
            {
                var isPermit = string.Equals(doc.DocumentType, "ResidentPermit", StringComparison.OrdinalIgnoreCase);
                var policy = isPermit ? permitPolicy : rqthPolicy;
                if (!IsPolicyActive(policy))
                {
                    continue;
                }

                var daysRemaining = doc.ExpiryDate.DayNumber - todayUtc.DayNumber;
                var matchingThresholds = policy!.LeadDays.Where(d => daysRemaining <= d).ToArray();
                if (matchingThresholds.Length == 0)
                {
                    continue;
                }

                var threshold = matchingThresholds.Min();
                var targetDateUtc = doc.ExpiryDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                var key = new ReminderDispatchKey(
                    policy.EventType,
                    doc.DocumentType,
                    doc.DocumentId,
                    threshold,
                    targetDateUtc);

                docCandidates.Add((doc, policy, daysRemaining, threshold, key));
            }
        }

        var allCandidateKeys = visitCandidates.Select(c => c.Key)
            .Concat(docCandidates.Select(c => c.Key))
            .ToArray();

        if (allCandidateKeys.Length == 0)
        {
            return new ReminderRunSummary(0, 0, 0, 0);
        }

        var existingDispatches = await policyLookup.GetExistingDispatchesAsync(allCandidateKeys, cancellationToken);

        var requestsToPublish = new List<PublishEventNotificationRequest>();
        var dispatchesToRecord = new List<ReminderDispatchKey>();
        var visitsToMark = new List<MedicalVisit>();
        var visitRemindersSent = 0;
        var documentExpiryAlertsSent = 0;

        var pendingVisits = visitCandidates.Where(c => !existingDispatches.Contains(c.Key)).ToArray();
        if (pendingVisits.Length > 0)
        {
            var employeeIds = pendingVisits.Select(c => c.Visit.EmployeeId).Distinct().ToArray();
            var contacts = await humanResourcesLookup.GetEmployeeContactsByIdsAsync(employeeIds, cancellationToken);

            foreach (var (visit, _, key) in pendingVisits)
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

                requestsToPublish.Add(new PublishEventNotificationRequest(
                    NotificationEventTypes.MedicalVisitReminder,
                    visit.EmployeeId,
                    "MedicalVisit",
                    visit.Id,
                    subject,
                    content));

                dispatchesToRecord.Add(key);
                visitsToMark.Add(visit);
                visitRemindersSent++;
            }
        }

        foreach (var (doc, policy, daysRemaining, threshold, key) in docCandidates)
        {
            if (existingDispatches.Contains(key))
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

            requestsToPublish.Add(new PublishEventNotificationRequest(
                policy.EventType,
                doc.EmployeeId,
                doc.DocumentType,
                doc.DocumentId,
                subject,
                content));

            dispatchesToRecord.Add(key);
            documentExpiryAlertsSent++;
        }

        var publishResult = await notificationPublisher.PublishEventBatchAsync(requestsToPublish, cancellationToken);

        if (dispatchesToRecord.Count > 0)
        {
            await policyLookup.RecordDispatchesAsync(dispatchesToRecord, nowUtc, cancellationToken);
        }

        if (visitsToMark.Count > 0)
        {
            foreach (var visit in visitsToMark)
            {
                visit.MarkReminderSent(nowUtc);
            }

            await visitRepository.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Daily health reminders completed: {VisitRemindersCount} visits, {DocAlertsSent} docs, {NotificationsCount} notifications, {DispatchedMessagesCount} messages.",
            visitRemindersSent,
            documentExpiryAlertsSent,
            publishResult.NotificationsCreated,
            publishResult.EmailsSent);

        return new ReminderRunSummary(
            visitRemindersSent,
            documentExpiryAlertsSent,
            publishResult.NotificationsCreated,
            publishResult.EmailsSent);
    }

    private static bool IsPolicyActive(NotificationPolicySnapshot? policy) =>
        policy is { IsEnabled: true, LeadDays.Count: > 0 } &&
        (policy.InAppEnabled || policy.EmailEnabled) &&
        (policy.NotifySubjectEmployee || policy.TargetRoleCodes.Count > 0);
}
