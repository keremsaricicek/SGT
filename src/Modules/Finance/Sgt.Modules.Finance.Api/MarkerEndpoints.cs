using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.Markers;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>RequestId: istemcinin ürettiği idempotency anahtarı (Spec 018 KK7). Note kişisel veya sağlık verisi içermez.</summary>
public sealed record MarkerRequest(Guid RequestId, Guid PlayerId, Guid ShiftId, string Currency, decimal Amount, DateOnly DueDate, string? Note, string ReasonCode);

public sealed record MarkerDecisionRequest(bool Approve, string ReasonCode);

/// <summary>Geri ödeme: Instrument Cash veya Chips. RepaymentId idempotency anahtarıdır.</summary>
public sealed record MarkerRepaymentRequest(Guid RepaymentId, Guid ShiftId, Instrument Instrument, decimal Amount, string ReasonCode);

/// <summary>Marker uçları (Spec 018). Para hareketi uçları insan uzman finans onayına tabidir.</summary>
public static class MarkerEndpoints
{
    public static IEndpointRouteBuilder MapMarkerEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/markers").RequireAuthorization(SgtClaims.Policy).WithTags("Markers");

        api.MapGet("/", async (Guid? playerId, string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListMarkersQuery, MarkerPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListMarkersQuery(request.TenantId, playerId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("marker.follow:view")
            .Produces<MarkerPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/", async (MarkerRequest body, IRequestContext request, ICommandHandler<RequestMarkerCommand, Guid> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestMarkerCommand(request.TenantId, body.RequestId, body.PlayerId, body.ShiftId, body.Currency, body.Amount, body.DueDate, body.Note, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/markers", new CreatedId(id)))))
            .RequirePermission("marker.issue:request")
            .ProducesCreatedCommand();

        api.MapPost("/{markerId:guid}/decision", async (Guid markerId, MarkerDecisionRequest body, IRequestContext request, ICommandHandler<DecideMarkerCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideMarkerCommand(request.TenantId, markerId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("marker.issue:approve")
            .ProducesNoContentCommand();

        api.MapPost("/{markerId:guid}/repayments", async (Guid markerId, MarkerRepaymentRequest body, IRequestContext request, ICommandHandler<RepayMarkerCommand, MarkerRepaymentResult> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RepayMarkerCommand(request.TenantId, markerId, body.RepaymentId, body.ShiftId, body.Instrument, body.Amount, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("marker.repayment:record")
            .Produces<MarkerRepaymentResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        return app;
    }

    private static bool ParseStatus(string? status, out MarkerListStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<MarkerListStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }
}
