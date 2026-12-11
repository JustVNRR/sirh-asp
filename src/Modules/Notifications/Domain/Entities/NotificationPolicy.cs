using System.Globalization;
using Sirh.BuildingBlocks.Domain.Primitives;
using Sirh.Modules.Notifications.Domain.Enums;

namespace Sirh.Modules.Notifications.Domain.Entities;

public sealed class NotificationPolicy : AuditableEntity
{
    private NotificationPolicy()
    {
    }

    public NotificationPolicy(
        string eventType,
        NotificationCategory category,
        string displayName,
        bool isEnabled,
        bool inAppEnabled,
        bool emailEnabled,
        IReadOnlyCollection<int> leadDays,
        bool notifySubjectEmployee,
        IReadOnlyCollection<string> targetRoleCodes,
        bool supportsLeadDays,
        bool supportsTargetRoles)
    {
        EventType = eventType.Trim();
        Category = category;
        DisplayName = displayName.Trim();
        SupportsLeadDays = supportsLeadDays;
        SupportsTargetRoles = supportsTargetRoles;
        Update(isEnabled, inAppEnabled, emailEnabled, leadDays, notifySubjectEmployee, targetRoleCodes);
    }

    public string EventType { get; private set; } = string.Empty;
    public NotificationCategory Category { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public bool IsEnabled { get; private set; }
    public bool InAppEnabled { get; private set; }
    public bool EmailEnabled { get; private set; }
    public string LeadDaysCsv { get; private set; } = string.Empty;
    public bool NotifySubjectEmployee { get; private set; }
    public string TargetRoleCodesCsv { get; private set; } = string.Empty;
    public bool SupportsLeadDays { get; private set; }
    public bool SupportsTargetRoles { get; private set; }

    public IReadOnlyList<int> GetLeadDays()
    {
        if (string.IsNullOrWhiteSpace(LeadDaysCsv))
        {
            return [];
        }

        return LeadDaysCsv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.Parse(s, CultureInfo.InvariantCulture))
            .Distinct()
            .OrderByDescending(d => d)
            .ToArray();
    }

    public IReadOnlyList<string> GetTargetRoleCodes()
    {
        if (string.IsNullOrWhiteSpace(TargetRoleCodesCsv))
        {
            return [];
        }

        return TargetRoleCodesCsv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public void Update(
        bool isEnabled,
        bool inAppEnabled,
        bool emailEnabled,
        IReadOnlyCollection<int> leadDays,
        bool notifySubjectEmployee,
        IReadOnlyCollection<string> targetRoleCodes)
    {
        IsEnabled = isEnabled;
        InAppEnabled = inAppEnabled;
        EmailEnabled = emailEnabled;
        NotifySubjectEmployee = notifySubjectEmployee;

        LeadDaysCsv = leadDays.Count == 0
            ? string.Empty
            : string.Join(',', leadDays
                .Distinct()
                .OrderByDescending(d => d)
                .Select(d => d.ToString(CultureInfo.InvariantCulture)));

        TargetRoleCodesCsv = targetRoleCodes.Count == 0
            ? string.Empty
            : string.Join(',', targetRoleCodes
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim().ToUpperInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase));
    }
}
