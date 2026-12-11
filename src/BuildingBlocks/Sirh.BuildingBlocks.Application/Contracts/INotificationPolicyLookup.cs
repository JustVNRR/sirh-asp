namespace Sirh.BuildingBlocks.Application.Contracts;

public sealed record NotificationPolicySnapshot(
    string EventType,
    bool IsEnabled,
    bool InAppEnabled,
    bool EmailEnabled,
    IReadOnlyList<int> LeadDays,
    bool NotifySubjectEmployee,
    IReadOnlyList<string> TargetRoleCodes);

public sealed record ReminderDispatchKey(
    string EventType,
    string ReferenceEntity,
    Guid ReferenceId,
    int ThresholdDays,
    DateTime TargetDateUtc);

public interface INotificationPolicyLookup
{
    Task<NotificationPolicySnapshot?> GetPolicyAsync(
        string eventType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlySet<ReminderDispatchKey>> GetExistingDispatchesAsync(
        IReadOnlyCollection<ReminderDispatchKey> keys,
        CancellationToken cancellationToken = default);

    Task RecordDispatchesAsync(
        IReadOnlyCollection<ReminderDispatchKey> keys,
        DateTime dispatchedAtUtc,
        CancellationToken cancellationToken = default);
}
