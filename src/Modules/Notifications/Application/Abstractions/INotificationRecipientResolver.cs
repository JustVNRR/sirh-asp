using Sirh.BuildingBlocks.Application.Contracts;

namespace Sirh.Modules.Notifications.Application.Abstractions;

public interface INotificationRecipientResolver
{
    Task<IReadOnlyDictionary<Guid, EmployeeContactDto>> GetEmployeeContactsByIdsAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, IReadOnlyList<EmployeeContactDto>>> ResolveRoleContactsAsync(
        IReadOnlyCollection<string> roleCodes,
        CancellationToken cancellationToken = default);
}
