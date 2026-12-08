using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Notifications.Application.Feed;
using Sgt.Modules.Notifications.Application.Intake;

namespace Sgt.Modules.Notifications.Api;

/// <summary>AnnouncementId idempotency anahtarıdır; Severity Info|Warning|Critical. Başlık ≤ 120, gövde ≤ 500; kişisel veri yazılmaz.</summary>
public sealed record AnnounceRequest(Guid AnnouncementId, string Severity, string Title, string Body, string ReasonCode);

public sealed record MarkedCount(int Count);

public sealed record UnreadCountResponse(int Count);

public static class NotificationsEndpoints
{
    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/notifications").RequireAuthorization(SgtClaims.Policy).WithTags("Notifications");

        // Okuma ve okundu işaretleme yalnız kimliği doğrulanmış kullanıcının KENDİ görünümüdür (kullanıcı/tenant kapsamlı); ayrı ekran izni gerekmez.
        api.MapGet("/", async (bool? unreadOnly, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext request, IQueryHandler<ListNotificationsQuery, NotificationPage> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListNotificationsQuery(request.TenantId, request.UserId, unreadOnly ?? false, beforeAt, beforeId, take ?? 50), ct)))
            .Produces<NotificationPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/unread-count", async (IRequestContext request, IQueryHandler<UnreadCountQuery, int> handler, CancellationToken ct) =>
            Results.Ok(new UnreadCountResponse(await handler.Handle(new UnreadCountQuery(request.TenantId, request.UserId), ct))))
            .Produces<UnreadCountResponse>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{notificationId:guid}/read", async (Guid notificationId, IRequestContext request, ICommandHandler<MarkReadCommand> handler, CancellationToken ct) =>
            (await handler.Handle(new MarkReadCommand(request.TenantId, request.UserId, notificationId), ct)).ToHttp())
            .ProducesNoContentCommand();

        api.MapPost("/read-all", async (IRequestContext request, ICommandHandler<MarkAllReadCommand, int> handler, CancellationToken ct) =>
            (await handler.Handle(new MarkAllReadCommand(request.TenantId, request.UserId), ct)).ToHttp(c => Results.Ok(new MarkedCount(c))))
            .Produces<MarkedCount>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/announcements", async (AnnounceRequest body, IRequestContext request, ICommandHandler<AnnounceCommand, Guid> handler, CancellationToken ct) =>
        {
            var reason = ReasonCode.Create(body.ReasonCode);
            if (reason.IsFailure)
            {
                return ResultHttpExtensions.Problem(reason.Error);
            }

            return (await handler.Handle(new AnnounceCommand(request.TenantId, body.AnnouncementId, body.Severity, body.Title, body.Body, request.Audit(reason.Value)), ct))
                .ToHttp(id => Results.Created($"/api/v1/notifications/{id}", new CreatedId(id)));
        }).RequirePermission("admin.notifications:publish")
            .ProducesCreatedCommand();

        return app;
    }
}
