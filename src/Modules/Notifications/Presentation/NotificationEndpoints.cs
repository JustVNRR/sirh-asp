using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.BuildingBlocks.Application.Pagination;
using Sirh.BuildingBlocks.Application.Querying;
using Sirh.BuildingBlocks.Domain.Results;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Application.Options;
using Sirh.Modules.Notifications.Domain.Constants;
using Sirh.Modules.Notifications.Domain.Enums;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Sirh.Modules.Notifications.Presentation;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/notifications")
            .WithTags("Notifications");

        group.MapGet("/", async (
                bool? isRead,
                CaseInsensitiveEnum<NotificationCategory>? category,
                INotificationService service,
                HttpContext httpContext,
                CancellationToken cancellationToken,
                int page = 1,
                int pageSize = 20) =>
            {
                var pagedRequest = new PagedRequest { Page = page, PageSize = pageSize };
                var result = await service.GetMyNotificationsAsync(isRead, category?.Value, pagedRequest, cancellationToken);
                return ToHttpResult(result, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsReadSelf)
            .Produces<PagedResult<NotificationDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/unread-count", async (
                INotificationService service,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetMyUnreadCountAsync(cancellationToken);
                return ToHttpResult(result, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsReadSelf)
            .Produces<UnreadCountDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/stream", async (
                HttpContext httpContext,
                ICurrentUser currentUser,
                INotificationLookup notificationLookup,
                INotificationRealtimeBroker realtimeBroker,
                IOptions<NotificationRealtimeOptions> realtimeOptions,
                IOptions<HttpJsonOptions> jsonOptions,
                IHostApplicationLifetime appLifetime) =>
            {
                if (!currentUser.IsAuthenticated ||
                    !currentUser.EmployeeId.HasValue ||
                    currentUser.EmployeeId.Value == Guid.Empty)
                {
                    return ToProblem(
                        Error.Forbidden(
                            "Notifications.Forbidden",
                            "Your account must be linked to an employee profile to access notifications."),
                        httpContext);
                }

                await StreamSseAsync(
                    httpContext,
                    currentUser.EmployeeId.Value,
                    notificationLookup,
                    realtimeBroker,
                    realtimeOptions.Value,
                    jsonOptions.Value.SerializerOptions,
                    appLifetime.ApplicationStopping);

                return Results.Empty;
            })
            .RequireAuthorization(NotificationPermissions.NotificationsReadSelf)
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPatch("/{id:guid}/read", async (
                Guid id,
                INotificationService service,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await service.MarkAsReadAsync(id, cancellationToken);
                return result.IsSuccess ? Results.NoContent() : ToProblem(result.Error, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsWriteSelf)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/read-all", async (
                INotificationService service,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await service.MarkAllAsReadAsync(cancellationToken);
                return result.IsSuccess ? Results.NoContent() : ToProblem(result.Error, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsWriteSelf)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapDelete("/{id:guid}", async (
                Guid id,
                INotificationService service,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await service.DeleteAsync(id, cancellationToken);
                return result.IsSuccess ? Results.NoContent() : ToProblem(result.Error, httpContext);
            })
            .RequireAuthorization(NotificationPermissions.NotificationsWriteSelf)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapNotificationPolicyEndpoints();

        return endpoints;
    }

    private static async Task StreamSseAsync(
        HttpContext httpContext,
        Guid employeeId,
        INotificationLookup notificationLookup,
        INotificationRealtimeBroker realtimeBroker,
        NotificationRealtimeOptions realtimeOptions,
        JsonSerializerOptions serializerOptions,
        CancellationToken appStopping)
    {
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            httpContext.RequestAborted,
            appStopping);
        var linkedCt = linkedCts.Token;

        // Subscribe before querying the initial unread count so no event is missed between the snapshot and stream start.
        using var subscription = realtimeBroker.Subscribe(employeeId);
        var initialUnreadCount = await notificationLookup.GetUnreadCountAsync(employeeId, linkedCt);

        httpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        httpContext.Response.StatusCode = StatusCodes.Status200OK;
        httpContext.Response.ContentType = "text/event-stream; charset=utf-8";
        httpContext.Response.Headers.CacheControl = "no-cache";
        httpContext.Response.Headers["X-Accel-Buffering"] = "no";

        await WriteSseEventAsync(
            httpContext.Response,
            "connected",
            eventId: null,
            new UnreadCountDto(initialUnreadCount),
            serializerOptions,
            linkedCt);

        var heartbeatInterval = TimeSpan.FromSeconds(Math.Clamp(realtimeOptions.HeartbeatIntervalSeconds, 5, 300));

        while (!linkedCt.IsCancellationRequested)
        {
            using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(linkedCt);
            heartbeatCts.CancelAfter(heartbeatInterval);

            bool hasData;
            try
            {
                hasData = await subscription.Reader.WaitToReadAsync(heartbeatCts.Token);
            }
            catch (OperationCanceledException) when (!linkedCt.IsCancellationRequested)
            {
                await httpContext.Response.WriteAsync(": heartbeat\n\n", linkedCt);
                await httpContext.Response.Body.FlushAsync(linkedCt);
                continue;
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (!hasData)
            {
                break;
            }

            while (subscription.Reader.TryRead(out var evt))
            {
                await WriteSseEventAsync(
                    httpContext.Response,
                    evt.EventType,
                    evt.EventId,
                    evt.Payload,
                    serializerOptions,
                    linkedCt);
            }
        }
    }

    private static async Task WriteSseEventAsync(
        HttpResponse response,
        string eventType,
        string? eventId,
        object payload,
        JsonSerializerOptions serializerOptions,
        CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(eventId))
        {
            sb.Append("id: ").Append(eventId).Append('\n');
        }

        sb.Append("event: ").Append(eventType).Append('\n');
        var json = JsonSerializer.Serialize(payload, payload.GetType(), serializerOptions);
        sb.Append("data: ").Append(json).Append("\n\n");

        await response.WriteAsync(sb.ToString(), cancellationToken);
        await response.Body.FlushAsync(cancellationToken);
    }

    internal static IResult ToHttpResult<T>(Result<T> result, HttpContext httpContext) =>
        result.IsSuccess ? Results.Ok(result.Value) : ToProblem(result.Error, httpContext);

    internal static IResult ToProblem(Error error, HttpContext httpContext)
    {
        var statusCode = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Locked => StatusCodes.Status423Locked,
            ErrorType.UnprocessableEntity => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status500InternalServerError
        };

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = error.Code,
            Detail = error.Message,
            Instance = httpContext.Request.Path
        };
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        return Results.Problem(problem);
    }
}
