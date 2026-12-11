using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.BuildingBlocks.Domain.Results;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Domain.Entities;

namespace Sirh.Modules.Notifications.Application.Services;

public sealed class NotificationPolicyService(
    INotificationPolicyRepository policyRepository,
    IIdentityUserProvisioningService identityLookup) : INotificationPolicyService
{
    private const int MinLeadDays = 1;
    private const int MaxLeadDays = 365;

    public async Task<Result<IReadOnlyList<NotificationPolicyDto>>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var policies = await policyRepository.GetAllAsync(cancellationToken);
        IReadOnlyList<NotificationPolicyDto> result = policies
            .OrderBy(p => p.EventType, StringComparer.OrdinalIgnoreCase)
            .Select(MapToDto)
            .ToArray();

        return Result.Success(result);
    }

    public async Task<Result<NotificationPolicyDto>> GetByEventTypeAsync(
        string eventType,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(eventType))
        {
            return Error.NotFound("NotificationPolicies.NotFound", "Notification policy was not found.");
        }

        var policy = await policyRepository.GetByEventTypeAsync(eventType.Trim(), cancellationToken);
        if (policy is null)
        {
            return Error.NotFound(
                "NotificationPolicies.NotFound",
                $"Notification policy '{eventType}' was not found.");
        }

        return MapToDto(policy);
    }

    public async Task<Result<NotificationPolicyDto>> UpdateAsync(
        string eventType,
        UpdateNotificationPolicyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(eventType))
        {
            return Error.NotFound("NotificationPolicies.NotFound", "Notification policy was not found.");
        }

        var policy = await policyRepository.GetByEventTypeAsync(eventType.Trim(), cancellationToken);
        if (policy is null)
        {
            return Error.NotFound(
                "NotificationPolicies.NotFound",
                $"Notification policy '{eventType}' was not found.");
        }

        var rowVersionResult = ValidateRowVersion(request.RowVersion, policy.RowVersion);
        if (rowVersionResult.IsFailure)
        {
            return rowVersionResult.Error;
        }

        var leadDays = (request.LeadDays ?? []).Distinct().OrderByDescending(d => d).ToArray();
        if (request.TargetRoleCodes is not null && request.TargetRoleCodes.Any(string.IsNullOrWhiteSpace))
        {
            return Error.Validation(
                "NotificationPolicies.InvalidTargetRole",
                "Target role codes cannot contain empty values.");
        }

        var rawRoleCodes = (request.TargetRoleCodes ?? [])
            .Select(c => c.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (!policy.SupportsLeadDays && leadDays.Length > 0)
        {
            return Error.Validation(
                "NotificationPolicies.LeadDaysNotSupported",
                $"Notification policy '{policy.EventType}' does not support leadDays.");
        }

        if (policy.SupportsLeadDays && leadDays.Any(d => d < MinLeadDays || d > MaxLeadDays))
        {
            return Error.Validation(
                "NotificationPolicies.InvalidLeadDays",
                $"Each leadDays threshold must be between {MinLeadDays} and {MaxLeadDays} days.");
        }

        if (!policy.SupportsTargetRoles && rawRoleCodes.Length > 0)
        {
            return Error.Validation(
                "NotificationPolicies.TargetRolesNotSupported",
                $"Notification policy '{policy.EventType}' does not support targetRoleCodes.");
        }

        if (request.IsEnabled)
        {
            if (!request.InAppEnabled && !request.EmailEnabled)
            {
                return Error.Validation(
                    "NotificationPolicies.ChannelRequired",
                    "At least one delivery channel (inAppEnabled or emailEnabled) must be active when the policy is enabled.");
            }

            if (!request.NotifySubjectEmployee && rawRoleCodes.Length == 0)
            {
                return Error.Validation(
                    "NotificationPolicies.RecipientRequired",
                    "At least one recipient (notifySubjectEmployee or targetRoleCodes) must be configured when the policy is enabled.");
            }

            if (policy.SupportsLeadDays && leadDays.Length == 0)
            {
                return Error.Validation(
                    "NotificationPolicies.LeadDaysRequired",
                    $"At least one leadDays threshold is required when '{policy.EventType}' is enabled.");
            }
        }

        IReadOnlyList<string> resolvedRoleCodes = [];
        if (rawRoleCodes.Length > 0)
        {
            var roleResult = await identityLookup.ResolveRoleCodesAsync(rawRoleCodes, cancellationToken);
            if (roleResult.IsFailure)
            {
                return roleResult.Error;
            }

            resolvedRoleCodes = roleResult.Value;
        }

        policy.Update(
            request.IsEnabled,
            request.InAppEnabled,
            request.EmailEnabled,
            leadDays,
            request.NotifySubjectEmployee,
            resolvedRoleCodes);

        await policyRepository.SaveChangesAsync(cancellationToken);

        return MapToDto(policy);
    }

    private static Result ValidateRowVersion(string? rowVersionBase64, byte[] currentRowVersion)
    {
        if (string.IsNullOrWhiteSpace(rowVersionBase64))
        {
            return Result.Success();
        }

        var trimmed = rowVersionBase64.Trim();
        Span<byte> buffer = stackalloc byte[trimmed.Length];
        if (!Convert.TryFromBase64String(trimmed, buffer, out var bytesWritten))
        {
            return Result.Failure(Error.Validation(
                "Concurrency.InvalidRowVersion",
                "RowVersion must be a valid Base64 string."));
        }

        if (currentRowVersion.Length > 0 && !buffer[..bytesWritten].SequenceEqual(currentRowVersion))
        {
            return Result.Failure(Error.Conflict(
                "Concurrency.Conflict",
                "The resource was modified concurrently. Please refresh and retry."));
        }

        return Result.Success();
    }

    private static NotificationPolicyDto MapToDto(NotificationPolicy policy) =>
        new(
            policy.EventType,
            policy.Category,
            policy.DisplayName,
            policy.IsEnabled,
            policy.InAppEnabled,
            policy.EmailEnabled,
            policy.GetLeadDays(),
            policy.NotifySubjectEmployee,
            policy.GetTargetRoleCodes(),
            policy.SupportsLeadDays,
            policy.SupportsTargetRoles,
            policy.UpdatedAtUtc,
            Convert.ToBase64String(policy.RowVersion));
}
