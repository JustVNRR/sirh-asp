using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Application.DTOs;

public sealed record NotificationDto(
    Guid Id,
    Guid RecipientEmployeeId,
    NotificationCategory Category,
    string? ReferenceEntity,
    Guid? ReferenceId,
    string Subject,
    string Content,
    bool IsRead,
    DateTime? ReadAtUtc,
    bool EmailSent,
    DateTime CreatedAtUtc);

public sealed record UnreadCountDto(int UnreadCount);

public sealed record EmailRetryRunSummary(
    int Processed,
    int Succeeded,
    int Failed);
