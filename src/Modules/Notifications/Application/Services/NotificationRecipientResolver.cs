using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.Modules.Notifications.Application.Abstractions;

namespace Sirh.Modules.Notifications.Application.Services;

public sealed class NotificationRecipientResolver(
    IHumanResourcesLookup humanResourcesLookup,
    IIdentityUserProvisioningService identityLookup) : INotificationRecipientResolver
{
    public Task<IReadOnlyDictionary<Guid, EmployeeContactDto>> GetEmployeeContactsByIdsAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default) =>
        humanResourcesLookup.GetEmployeeContactsByIdsAsync(employeeIds, cancellationToken);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<EmployeeContactDto>>> ResolveRoleContactsAsync(
        IReadOnlyCollection<string> roleCodes,
        CancellationToken cancellationToken = default)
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
