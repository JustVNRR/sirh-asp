using Sirh.BuildingBlocks.Domain.Results;
using Sirh.Modules.Notifications.Application.DTOs;

namespace Sirh.Modules.Notifications.Application.Abstractions;

public interface INotificationPolicyService
{
    Task<Result<IReadOnlyList<NotificationPolicyDto>>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Result<NotificationPolicyDto>> GetByEventTypeAsync(string eventType, CancellationToken cancellationToken = default);

    Task<Result<NotificationPolicyDto>> UpdateAsync(
        string eventType,
        UpdateNotificationPolicyRequest request,
        CancellationToken cancellationToken = default);
}
