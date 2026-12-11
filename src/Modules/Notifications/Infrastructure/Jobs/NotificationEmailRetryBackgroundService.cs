using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.Options;

namespace Sirh.Modules.Notifications.Infrastructure.Jobs;

public sealed class NotificationEmailRetryBackgroundService(
    IServiceScopeFactory scopeFactory,
    IDistributedJobLock distributedJobLock,
    IOptions<NotificationEmailRetryOptions> options,
    ILogger<NotificationEmailRetryBackgroundService> logger) : BackgroundService
{
    private const string LockResourceName = "sirh:notifications:email-retry";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Notification email retry background service is disabled.");
            return;
        }

        var intervalSeconds = Math.Clamp(options.Value.IntervalSeconds, 10, 3600);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await using var jobLock = await distributedJobLock.TryAcquireAsync(LockResourceName, stoppingToken);
                if (jobLock is null)
                {
                    logger.LogDebug("Skipping notification email retry cycle: another instance holds the distributed lock.");
                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                var job = scope.ServiceProvider.GetRequiredService<INotificationEmailRetryJob>();
                await job.RunAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled exception while executing notification email retry job.");
            }
        }
    }
}
