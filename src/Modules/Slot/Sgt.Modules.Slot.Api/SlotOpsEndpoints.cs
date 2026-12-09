using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Slot.Application.Counts;
using Sgt.Modules.Slot.Application.Handpays;
using Sgt.Modules.Slot.Application.Integration;
using Sgt.Modules.Slot.Application.Sessions;
using Sgt.Modules.Slot.Application.Tito;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Api;

/// <summary>HandpayId istemci idempotency anahtarıdır. TaxPercent boşsa 0 (kesinti kapalı). Not alanına kişisel/sağlık verisi yazılmaz.</summary>
public sealed record RecordHandpayRequest(
    Guid HandpayId, string AssetNumber, HandpayKind Kind, decimal Amount, string Currency, DateTimeOffset OccurredAt, string Note, string ReasonCode,
    decimal? TaxPercent = null, Guid? PlayerId = null);

public sealed record DecideHandpayRequest(bool Approve, string ReasonCode);

/// <summary>CountId istemci idempotency anahtarıdır; tutar makinenin para biriminde sayılan nakittir.</summary>
public sealed record RecordDropCountRequest(Guid CountId, string AssetNumber, decimal Counted, string ReasonCode, string? Note = null);

public sealed record RequestDropReversalRequest(Guid ReversalId, string Note, string ReasonCode);

public sealed record CardInRequest(Guid SessionId, string AssetNumber, Guid PlayerId, string ReasonCode);

public sealed record DefineVendorMappingRequest(string Source, string VendorMachineId, string AssetNumber, string ReasonCode);

/// <summary>Kaynak dosyasının içeriği (ör. NEXIO dışa aktarma JSON'u).</summary>
public sealed record IngestFeedRequest(string Source, string Content, string ReasonCode);

/// <summary>Elle bilet girişi (güvenilir kaynak yokken; sıkı izin). TicketId idempotency anahtarı; ValidityDays boşsa 30; numara 8-24 rakam; makine kayıtlı ve para birimi makineyle aynı olmalı.</summary>
public sealed record IssueTitoRequest(Guid TicketId, string ValidationNumber, string AssetNumber, decimal Amount, string Currency, DateTimeOffset IssuedAt, string ReasonCode, int? ValidityDays = null);

public sealed record RedeemTitoRequest(string ValidationNumber, string ReasonCode);

public sealed record RedeemTitoAtMachineRequest(string ValidationNumber, string AssetNumber, string ReasonCode);

/// <summary>İptal açıklaması kişisel/sağlık verisi içermez.</summary>
public sealed record RequestTitoVoidRequest(string Note, string ReasonCode);

public static class SlotOpsEndpoints
{
    private const long IngestMaxBytes = 6 * 1024 * 1024;

    public static IEndpointRouteBuilder MapSlotOpsEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/handpays", async (RecordHandpayRequest body, IRequestContext request, ICommandHandler<RecordHandpayCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordHandpayCommand(
                    request.TenantId, body.HandpayId, body.AssetNumber, body.Kind, body.Amount, body.Currency, body.TaxPercent ?? 0, body.PlayerId, body.OccurredAt, body.Note, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/handpays/{id}", new CreatedId(id)))))
            .RequirePermission("slot.jackpot:record")
            .ProducesCreatedCommand();

        api.MapGet("/handpays", async (HandpayStatus? status, int? take, IRequestContext request, IQueryHandler<ListHandpaysQuery, IReadOnlyList<HandpayView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListHandpaysQuery(request.TenantId, status, take ?? 100), ct)))
            .RequirePermission("slot.jackpot:view")
            .Produces<IReadOnlyList<HandpayView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/handpays/{handpayId:guid}/decide", async (Guid handpayId, DecideHandpayRequest body, IRequestContext request, ICommandHandler<DecideHandpayCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideHandpayCommand(request.TenantId, handpayId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("slot.jackpot:approve")
            .ProducesNoContentCommand();

        api.MapPost("/tito", async (IssueTitoRequest body, IRequestContext request, ICommandHandler<IssueTitoCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new IssueTitoCommand(
                    request.TenantId, body.TicketId, body.ValidationNumber, body.AssetNumber, body.Amount, body.Currency, body.IssuedAt, body.ValidityDays ?? Sgt.Modules.Slot.Domain.TitoTicket.DefaultValidityDays, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/tito/{id}", new CreatedId(id)))))
            .RequirePermission("slot.tito:issue_manual")
            .ProducesCreatedCommand();

        api.MapGet("/tito", async (TitoStatus? status, int? take, IRequestContext request, IQueryHandler<ListTitoQuery, IReadOnlyList<TitoView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListTitoQuery(request.TenantId, status, take ?? 100), ct)))
            .RequirePermission("slot.tito:view")
            .Produces<IReadOnlyList<TitoView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/tito/redeem", async (RedeemTitoRequest body, IRequestContext request, ICommandHandler<RedeemTitoCommand, TitoRedemption> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RedeemTitoCommand(request.TenantId, body.ValidationNumber, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("cage.tito:redeem")
            .Produces<TitoRedemption>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/tito/{ticketId:guid}/redeem-decision", async (Guid ticketId, DecideHandpayRequest body, IRequestContext request, ICommandHandler<DecideTitoRedeemCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideTitoRedeemCommand(request.TenantId, ticketId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("cage.tito:approve")
            .ProducesNoContentCommand();

        api.MapPost("/tito/machine-redeem", async (RedeemTitoAtMachineRequest body, IRequestContext request, ICommandHandler<RedeemTitoAtMachineCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RedeemTitoAtMachineCommand(request.TenantId, body.ValidationNumber, body.AssetNumber, audit), ct)).ToHttp()))
            .RequirePermission("slot.tito:machine_redeem")
            .ProducesNoContentCommand();

        api.MapPost("/tito/{ticketId:guid}/void-requests", async (Guid ticketId, RequestTitoVoidRequest body, IRequestContext request, ICommandHandler<RequestTitoVoidCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestTitoVoidCommand(request.TenantId, ticketId, body.Note, audit), ct)).ToHttp()))
            .RequirePermission("slot.tito:void")
            .ProducesNoContentCommand();

        api.MapPost("/tito/{ticketId:guid}/void-decision", async (Guid ticketId, DecideHandpayRequest body, IRequestContext request, ICommandHandler<DecideTitoVoidCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideTitoVoidCommand(request.TenantId, ticketId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("slot.tito:void_approve")
            .ProducesNoContentCommand();

        api.MapPost("/tito/expire", async (SlotReasonRequest body, IRequestContext request, ICommandHandler<ExpireTitoCommand, ExpireTitoReport> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ExpireTitoCommand(request.TenantId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("slot.tito:expire")
            .Produces<ExpireTitoReport>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/tito/reconciliation", async (DateTimeOffset from, DateTimeOffset to, IRequestContext request, IQueryHandler<TitoReconciliationQuery, Result<IReadOnlyList<TitoReconciliationLine>>> handler, CancellationToken ct) =>
            (await handler.Handle(new TitoReconciliationQuery(request.TenantId, from, to), ct)).ToHttp(Results.Ok))
            .RequirePermission("slot.tito:view")
            .Produces<IReadOnlyList<TitoReconciliationLine>>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/drop-counts", async (RecordDropCountRequest body, IRequestContext request, ICommandHandler<RecordDropCountCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordDropCountCommand(request.TenantId, body.CountId, body.AssetNumber, body.Counted, body.Note ?? string.Empty, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/drop-counts/{id}", new CreatedId(id)))))
            .RequirePermission("slot.drop_count:count")
            .ProducesCreatedCommand();

        api.MapGet("/drop-counts", async (Guid? machineId, int? take, IRequestContext request, IQueryHandler<ListDropCountsQuery, IReadOnlyList<DropCountView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListDropCountsQuery(request.TenantId, machineId, take ?? 100), ct)))
            .RequirePermission("slot.drop_count:view")
            .Produces<IReadOnlyList<DropCountView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/drop-counts/{countId:guid}/reversals", async (Guid countId, RequestDropReversalRequest body, IRequestContext request, ICommandHandler<RequestDropReversalCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestDropReversalCommand(request.TenantId, body.ReversalId, countId, body.Note, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/drop-count-reversals/{id}", new CreatedId(id)))))
            .RequirePermission("slot.drop_count:request_reversal")
            .ProducesCreatedCommand();

        api.MapGet("/drop-count-reversals", async (int? take, IRequestContext request, IQueryHandler<ListDropReversalsQuery, IReadOnlyList<DropReversalView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListDropReversalsQuery(request.TenantId, take ?? 100), ct)))
            .RequirePermission("slot.drop_count:view")
            .Produces<IReadOnlyList<DropReversalView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/drop-count-reversals/{reversalId:guid}/decide", async (Guid reversalId, DecideHandpayRequest body, IRequestContext request, ICommandHandler<DecideDropReversalCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideDropReversalCommand(request.TenantId, reversalId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("slot.drop_count:approve_reversal")
            .ProducesNoContentCommand();

        api.MapPost("/sessions/card-in", async (CardInRequest body, IRequestContext request, ICommandHandler<CardInCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CardInCommand(request.TenantId, body.SessionId, body.AssetNumber, body.PlayerId, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/sessions/{id}", new CreatedId(id)))))
            .RequirePermission("slot.sessions:card_in")
            .ProducesCreatedCommand();

        api.MapPost("/sessions/{sessionId:guid}/card-out", async (Guid sessionId, SlotReasonRequest body, IRequestContext request, ICommandHandler<CardOutCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CardOutCommand(request.TenantId, sessionId, audit), ct)).ToHttp()))
            .RequirePermission("slot.sessions:card_out")
            .ProducesNoContentCommand();

        api.MapGet("/sessions", async (bool? openOnly, Guid? playerId, int? take, IRequestContext request, IQueryHandler<ListSessionsQuery, IReadOnlyList<SlotSessionView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListSessionsQuery(request.TenantId, openOnly ?? false, playerId, take ?? 100), ct)))
            .RequirePermission("slot.sessions:view")
            .Produces<IReadOnlyList<SlotSessionView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/integration/vendor-mappings", async (string? source, int? take, IRequestContext request, IQueryHandler<ListVendorMappingsQuery, IReadOnlyList<VendorMappingView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListVendorMappingsQuery(request.TenantId, source ?? "Nexio", take ?? 200), ct)))
            .RequirePermission("slot.integration:view")
            .Produces<IReadOnlyList<VendorMappingView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/integration/vendor-mappings", async (DefineVendorMappingRequest body, IRequestContext request, ICommandHandler<DefineVendorMappingCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineVendorMappingCommand(request.TenantId, body.Source, body.VendorMachineId, body.AssetNumber, audit), ct)).ToHttp()))
            .RequirePermission("slot.integration:map")
            .ProducesNoContentCommand();

        api.MapPost("/integration/ingest", async (IngestFeedRequest body, IRequestContext request, ICommandHandler<IngestFeedCommand, IngestReport> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new IngestFeedCommand(request.TenantId, body.Source, body.Content, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("slot.integration:ingest")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(IngestMaxBytes))
            .Produces<IngestReport>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        return api;
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
