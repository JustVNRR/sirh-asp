using Sirh.BuildingBlocks.Domain.Primitives;

namespace Sirh.Modules.Notifications.Domain.Entities;

public sealed class ReminderDispatch : Entity
{
    private ReminderDispatch()
    {
    }

    public ReminderDispatch(
        string eventType,
        string referenceEntity,
        Guid referenceId,
        int thresholdDays,
        DateTime targetDateUtc,
        DateTime dispatchedAtUtc)
    {
        EventType = eventType.Trim();
        ReferenceEntity = referenceEntity.Trim();
        ReferenceId = referenceId;
        ThresholdDays = thresholdDays;
        TargetDateUtc = NormalizeUtc(targetDateUtc);
        DispatchedAtUtc = NormalizeUtc(dispatchedAtUtc);
    }

    public string EventType { get; private set; } = string.Empty;
    public string ReferenceEntity { get; private set; } = string.Empty;
    public Guid ReferenceId { get; private set; }
    public int ThresholdDays { get; private set; }
    public DateTime TargetDateUtc { get; private set; }
    public DateTime DispatchedAtUtc { get; private set; }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
