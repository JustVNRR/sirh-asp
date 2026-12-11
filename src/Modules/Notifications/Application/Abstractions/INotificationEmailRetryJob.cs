using Sirh.Modules.Notifications.Application.DTOs;

namespace Sirh.Modules.Notifications.Application.Abstractions;

public interface INotificationEmailRetryJob
{
    Task<EmailRetryRunSummary> RunAsync(CancellationToken cancellationToken = default);
}
