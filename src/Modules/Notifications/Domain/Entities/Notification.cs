using Sirh.BuildingBlocks.Domain.Primitives;
using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Domain.Entities;

public sealed class Notification : AuditableEntity
{
    private const int MaxEmailErrorLength = 500;

    private Notification()
    {
    }

    public Notification(
        Guid recipientEmployeeId,
        NotificationCategory category,
        string? referenceEntity,
        Guid? referenceId,
        string subject,
        string content,
        string? recipientEmail = null,
        bool sendEmail = false,
        bool isVisibleInApp = true)
    {
        RecipientEmployeeId = recipientEmployeeId;
        Category = category;
        ReferenceEntity = string.IsNullOrWhiteSpace(referenceEntity) ? null : referenceEntity.Trim();
        ReferenceId = referenceId;
        Subject = subject.Trim();
        Content = content.Trim();
        IsRead = false;
        IsVisibleInApp = isVisibleInApp;

        var normalizedEmail = string.IsNullOrWhiteSpace(recipientEmail) ? null : recipientEmail.Trim();
        if (sendEmail && normalizedEmail is not null)
        {
            RecipientEmail = normalizedEmail;
            EmailStatus = NotificationEmailStatus.Pending;
        }
        else
        {
            RecipientEmail = null;
            EmailStatus = NotificationEmailStatus.NotRequested;
        }
    }

    public Guid RecipientEmployeeId { get; private set; }
    public NotificationCategory Category { get; private set; }
    public string? ReferenceEntity { get; private set; }
    public Guid? ReferenceId { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public bool IsRead { get; private set; }
    public DateTime? ReadAtUtc { get; private set; }
    public bool IsVisibleInApp { get; private set; } = true;
    public bool EmailSent { get; private set; }

    public string? RecipientEmail { get; private set; }
    public NotificationEmailStatus EmailStatus { get; private set; }
    public int EmailAttemptCount { get; private set; }
    public string? EmailLastError { get; private set; }
    public DateTime? EmailSentAtUtc { get; private set; }

    public void MarkAsRead(DateTime readAtUtc)
    {
        if (IsRead)
        {
            return;
        }

        IsRead = true;
        ReadAtUtc = NormalizeUtc(readAtUtc);
    }

    public void MarkEmailSent(DateTime sentAtUtc)
    {
        EmailSent = true;
        EmailStatus = NotificationEmailStatus.Sent;
        EmailSentAtUtc = NormalizeUtc(sentAtUtc);
        EmailAttemptCount++;
        EmailLastError = null;
    }

    public void MarkEmailFailed(string? errorMessage)
    {
        EmailSent = false;
        EmailStatus = NotificationEmailStatus.Failed;
        EmailAttemptCount++;

        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            EmailLastError = "Unknown email delivery error.";
            return;
        }

        var trimmed = errorMessage.Trim();
        EmailLastError = trimmed.Length <= MaxEmailErrorLength
            ? trimmed
            : trimmed[..MaxEmailErrorLength];
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
