using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Domain.Constants;

namespace Sirh.Modules.Notifications.Presentation;

internal static class NotificationPolicyEndpoints
{
    public static IEndpointRouteBuilder MapNotificationPolicyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/notification-policies")
            .WithTags("Notification Policies");

        group.MapGet("/", async (
                INotificationPolicyService service,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAllAsync(cancellationToken);
                return NotificationEndpoints.ToHttpResult(result, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsManage)
            .Produces<IReadOnlyList<NotificationPolicyDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/{eventType}", async (
                string eventType,
                INotificationPolicyService service,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetByEventTypeAsync(eventType, cancellationToken);
                return NotificationEndpoints.ToHttpResult(result, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsManage)
            .Produces<NotificationPolicyDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{eventType}", async (
                string eventType,
                UpdateNotificationPolicyRequest request,
                INotificationPolicyService service,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await service.UpdateAsync(eventType, request, cancellationToken);
                return NotificationEndpoints.ToHttpResult(result, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsManage)
            .Produces<NotificationPolicyDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }
}
