using Microsoft.Extensions.Logging;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Domain.Entities;
using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Application.Services;

public sealed class NotificationPublisher(
    INotificationRepository notificationRepository,
    INotificationPolicyRepository policyRepository,
    IHumanResourcesLookup humanResourcesLookup,
    IIdentityUserProvisioningService identityLookup,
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

            var hasEmailTarget = item.SendEmail && !string.IsNullOrWhiteSpace(item.RecipientEmail);
            if (!item.VisibleInApp && !hasEmailTarget)
            {
                continue;
            }

            notifications.Add(new Notification(
                item.RecipientEmployeeId,
                category,
                item.ReferenceEntity,
                item.ReferenceId,
                item.Subject,
                item.Content,
                item.RecipientEmail,
                item.SendEmail,
                item.VisibleInApp));
        }

        if (notifications.Count == 0)
        {
            return new NotificationPublishResult(0, 0);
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

    public Task<NotificationPublishResult> PublishEventAsync(
        PublishEventNotificationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return PublishEventBatchAsync([request], cancellationToken);
    }

    public async Task<NotificationPublishResult> PublishEventBatchAsync(
        IReadOnlyCollection<PublishEventNotificationRequest> requests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);

        if (requests.Count == 0)
        {
            return new NotificationPublishResult(0, 0);
        }

        var policies = (await policyRepository.GetAllAsync(cancellationToken))
            .ToDictionary(p => p.EventType, StringComparer.OrdinalIgnoreCase);

        var activeRequests = new List<(PublishEventNotificationRequest Request, NotificationPolicy Policy)>(requests.Count);
        foreach (var request in requests)
        {
            if (string.IsNullOrWhiteSpace(request.EventType) ||
                !policies.TryGetValue(request.EventType.Trim(), out var policy) ||
                !policy.IsEnabled ||
                (!policy.InAppEnabled && !policy.EmailEnabled))
            {
                continue;
            }

            activeRequests.Add((request, policy));
        }

        if (activeRequests.Count == 0)
        {
            return new NotificationPublishResult(0, 0);
        }

        var subjectEmployeeIds = activeRequests
            .Where(x => x.Policy.NotifySubjectEmployee &&
                        x.Request.SubjectEmployeeId.HasValue &&
                        x.Request.SubjectEmployeeId.Value != Guid.Empty)
            .Select(x => x.Request.SubjectEmployeeId!.Value)
            .Distinct()
            .ToArray();

        var subjectContacts = subjectEmployeeIds.Length > 0
            ? await humanResourcesLookup.GetEmployeeContactsByIdsAsync(subjectEmployeeIds, cancellationToken)
            : new Dictionary<Guid, EmployeeContactDto>();

        var roleCodes = activeRequests
            .SelectMany(x => x.Policy.GetTargetRoleCodes())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var roleContacts = await ResolveRoleContactsAsync(roleCodes, cancellationToken);

        var itemsToPublish = new List<PublishNotificationItem>();
        foreach (var (request, policy) in activeRequests)
        {
            var recipients = new Dictionary<Guid, EmployeeContactDto>();

            if (policy.NotifySubjectEmployee &&
                request.SubjectEmployeeId.HasValue &&
                subjectContacts.TryGetValue(request.SubjectEmployeeId.Value, out var subjectContact) &&
                subjectContact.IsActive)
            {
                recipients.TryAdd(subjectContact.EmployeeId, subjectContact);
            }

            foreach (var roleCode in policy.GetTargetRoleCodes())
            {
                if (!roleContacts.TryGetValue(roleCode, out var contactsForRole))
                {
                    continue;
                }

                foreach (var contact in contactsForRole)
                {
                    recipients.TryAdd(contact.EmployeeId, contact);
                }
            }

            foreach (var recipient in recipients.Values)
            {
                itemsToPublish.Add(new PublishNotificationItem(
                    recipient.EmployeeId,
                    policy.Category.ToString(),
                    request.ReferenceEntity,
                    request.ReferenceId,
                    request.Subject,
                    request.Content,
                    recipient.Email,
                    SendEmail: policy.EmailEnabled,
                    VisibleInApp: policy.InAppEnabled));
            }
        }

        return await PublishBatchAsync(itemsToPublish, cancellationToken);
    }

    private async Task<Dictionary<string, IReadOnlyList<EmployeeContactDto>>> ResolveRoleContactsAsync(
        IReadOnlyCollection<string> roleCodes,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyList<EmployeeContactDto>>(StringComparer.OrdinalIgnoreCase);
        if (roleCodes.Count == 0)
        {
            return result;
        }

        var userIdsByRole = new Dictionary<string, IReadOnlyCollection<Guid>>(StringComparer.OrdinalIgnoreCase);
        var allUserIds = new HashSet<Guid>();

        foreach (var roleCode in roleCodes)
        {
            var userIds = await identityLookup.GetUserIdsByRoleAsync(roleCode, cancellationToken);
            userIdsByRole[roleCode] = userIds;
            foreach (var userId in userIds)
            {
                allUserIds.Add(userId);
            }
        }

        var contactsByUserId = allUserIds.Count > 0
            ? (await humanResourcesLookup.GetActiveEmployeesByUserIdsAsync(allUserIds.ToArray(), cancellationToken))
            .ToDictionary(c => c.UserId)
            : new Dictionary<Guid, EmployeeContactDto>();

        foreach (var (roleCode, userIds) in userIdsByRole)
        {
            var matched = new List<EmployeeContactDto>();
            foreach (var userId in userIds)
            {
                if (contactsByUserId.TryGetValue(userId, out var contact))
                {
                    matched.Add(contact);
                }
            }

            result[roleCode] = matched;
        }

        return result;
    }
}
