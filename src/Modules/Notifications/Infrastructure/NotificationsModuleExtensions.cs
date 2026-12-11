using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.BuildingBlocks.Infrastructure.Persistence;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.Options;
using Sirh.Modules.Notifications.Application.Services;
using Sirh.Modules.Notifications.Infrastructure.Jobs;
using Sirh.Modules.Notifications.Infrastructure.Persistence;
using Sirh.Modules.Notifications.Infrastructure.Realtime;

namespace Sirh.Modules.Notifications.Infrastructure;

public static class NotificationsModuleExtensions
{
    public static IServiceCollection AddNotificationsModule(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IServiceProvider, DbContextOptionsBuilder>? configureDbContext = null)
    {
        if (configureDbContext is not null)
        {
            services.AddDbContext<NotificationsDbContext>(configureDbContext);
        }
        else
        {
            services.AddDbContext<NotificationsDbContext>((sp, options) =>
            {
                var config = sp.GetRequiredService<IConfiguration>();
                var connectionString = config.GetConnectionString("DefaultConnection")
                    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is required.");

                options.UseSqlServer(connectionString, sql =>
                        sql.MigrationsHistoryTable("__EFMigrationsHistory", NotificationsDbContext.Schema))
                    .AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>());
            });
        }

        services.Configure<NotificationEmailRetryOptions>(
            configuration.GetSection(NotificationEmailRetryOptions.SectionName));
        services.Configure<NotificationRealtimeOptions>(
            configuration.GetSection(NotificationRealtimeOptions.SectionName));

        services.AddSingleton<INotificationRealtimeBroker, InMemoryNotificationRealtimeBroker>();
        services.AddScoped<INotificationRecipientResolver, NotificationRecipientResolver>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationPolicyRepository, NotificationPolicyRepository>();
        services.AddScoped<INotificationLookup, NotificationLookupService>();
        services.AddScoped<INotificationPolicyLookup, NotificationPolicyLookupService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationPolicyService, NotificationPolicyService>();
        services.AddScoped<INotificationPublisher, NotificationPublisher>();
        services.AddScoped<INotificationEmailRetryJob, NotificationEmailRetryJob>();
        services.AddScoped<NotificationsDbSeeder>();
        services.AddHostedService<NotificationEmailRetryBackgroundService>();

        return services;
    }

    public static async Task SeedNotificationsAsync(
        this IServiceProvider serviceProvider,
        CancellationToken cancellationToken = default)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var seeder = scope.ServiceProvider.GetRequiredService<NotificationsDbSeeder>();
        await seeder.SeedAsync(cancellationToken);
    }
}
