using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Application.DTOs;

public sealed record NotificationPolicyDto(
    string EventType,
    NotificationCategory Category,
    string DisplayName,
    bool IsEnabled,
    bool InAppEnabled,
    bool EmailEnabled,
    IReadOnlyList<int> LeadDays,
    bool NotifySubjectEmployee,
    IReadOnlyList<string> TargetRoleCodes,
    bool SupportsLeadDays,
    bool SupportsTargetRoles,
    DateTime UpdatedAtUtc,
    string RowVersion);

public sealed record UpdateNotificationPolicyRequest(
    bool IsEnabled,
    bool InAppEnabled,
    bool EmailEnabled,
    IReadOnlyList<int>? LeadDays,
    bool NotifySubjectEmployee,
    IReadOnlyList<string>? TargetRoleCodes,
    string? RowVersion);
