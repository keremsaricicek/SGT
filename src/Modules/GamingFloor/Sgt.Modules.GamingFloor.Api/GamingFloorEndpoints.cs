using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.GamingFloor.Application.Dealers;
using Sgt.Modules.GamingFloor.Application.Hands;
using Sgt.Modules.GamingFloor.Application.Ratings;
using Sgt.Modules.GamingFloor.Application.Rfid;
using Sgt.Modules.GamingFloor.Application.Slots;
using Sgt.Modules.GamingFloor.Application.Tables;
using Sgt.Modules.GamingFloor.Application.Terminals;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.GamingFloor.Domain;
using Sgt.Modules.GamingFloor.Domain.Slots;

namespace Sgt.Modules.GamingFloor.Api;

public sealed record DefineTableRequest(
    string Code, GameType GameType, string Currency, decimal MinBet, decimal MaxBet, decimal HouseEdgePercent, int HandsPerHour, string ReasonCode);

public sealed record FloorReasonRequest(string ReasonCode);

/// <summary>AssignmentId idempotency anahtarıdır. DealerCode personel kısa kodudur (A-Z, 0-9, -); kişisel veri yazılmaz.</summary>
public sealed record AssignDealerRequest(Guid AssignmentId, Guid TableId, Guid DealerId, string DealerCode, string ReasonCode);

/// <summary>Düzenleme: kod ve para birimi değişmez (Spec 058).</summary>
public sealed record UpdateTableRequest(GameType GameType, decimal MinBet, decimal MaxBet, decimal HouseEdgePercent, int HandsPerHour, string ReasonCode);

/// <summary>ClosingStock: kapanışta sayılan chip/plak toplamı (masa para biriminde); boşsa masa win hesaplanmaz (Spec 057).</summary>
public sealed record CloseTableRequest(string ReasonCode, decimal? ClosingStock = null);

/// <summary>Seat 1-12 ve OpeningChips (masaya getirilen chip) isteğe bağlıdır.</summary>
public sealed record StartRatingRequest(Guid TableId, Guid PlayerId, string ReasonCode, int? Seat = null, decimal? OpeningChips = null);

/// <summary>Oyuncu kartı X-Terminal'deki okuyucudan okutulur (Spec 029).</summary>
public sealed record SeatByCardRequest(Guid TableId, string ReasonCode, int? Seat = null, decimal? OpeningChips = null);

/// <summary>OpeningStock masa para biriminde, boşsa 0 (Spec 028).</summary>
public sealed record OpenTableRequest(string ReasonCode, decimal? OpeningStock = null);

/// <summary>El sonu: RequestId istemci idempotency anahtarıdır; ChipDelta + kazanç / − kayıp (Spec 027).</summary>
public sealed record RecordHandRequest(Guid RequestId, decimal Bet, decimal ChipDelta, string ReasonCode);

public sealed record ChipAdjustmentRequest(Guid RequestId, decimal ChipDelta, string ReasonCode);

public sealed record RegisterTerminalRequest(string Code, TerminalKind Kind, string ReasonCode);

public sealed record RatingValuesRequest(decimal AverageBet, decimal? PlayerResult, string ReasonCode);

public sealed record DefineSlotMachineRequest(string AssetNumber, string Area, string Manufacturer, string Model, decimal Denomination, string Currency, string ReasonCode);

/// <summary>Reference: istemcinin okuma kimliği (idempotency).</summary>
public sealed record MeterReadingRequest(
    string AssetNumber, DateTimeOffset ReadAt, decimal CoinIn, decimal CoinOut, decimal Jackpot, long GamesPlayed, bool IsReset, string? Note, string Reference, string ReasonCode);

public sealed record ImportRequest(string Csv, string ReasonCode);

/// <summary>Canlı oyun ekranları (Spec 007).</summary>
public static class GamingFloorEndpoints
{
    /// <summary>Cihaz sırrı başlığı (Spec 027 KK2); terminal adı X-Terminal başlığıdır.</summary>
    public const string DeviceKeyHeader = "X-Terminal-Key";

    public static IEndpointRouteBuilder MapGamingFloorEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/floor").RequireAuthorization(SgtClaims.Policy).WithTags("GamingFloor");

        api.MapGet("/tables", async (IRequestContext request, IQueryHandler<ListTablesQuery, IReadOnlyList<TableView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListTablesQuery(request.TenantId), ct)))
            .RequirePermission("live.tables:view")
            .Produces<IReadOnlyList<TableView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/tables", async (DefineTableRequest body, IRequestContext request, ICommandHandler<DefineTableCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineTableCommand(request.TenantId, body.Code, body.GameType, body.Currency, body.MinBet, body.MaxBet, body.HouseEdgePercent, body.HandsPerHour, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/floor/tables/{id}", new CreatedId(id)))))
            .RequirePermission("live.tables:define")
            .ProducesCreatedCommand();

        api.MapPost("/tables/{tableId:guid}/open", async (Guid tableId, OpenTableRequest body, IRequestContext request, OpenTableSessionHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new TableSessionCommand(request.TenantId, tableId, audit, body.OpeningStock ?? 0m), ct)).ToHttp()))
            .RequirePermission("live.table_session:open")
            .ProducesNoContentCommand();

        api.MapPut("/tables/{tableId:guid}", async (Guid tableId, UpdateTableRequest body, IRequestContext request, ICommandHandler<UpdateTableCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new UpdateTableCommand(request.TenantId, tableId, body.GameType, body.MinBet, body.MaxBet, body.HouseEdgePercent, body.HandsPerHour, audit), ct)).ToHttp()))
            .RequirePermission("live.tables:edit")
            .ProducesNoContentCommand();

        api.MapPost("/tables/{tableId:guid}/deactivate", async (Guid tableId, FloorReasonRequest body, IRequestContext request, ICommandHandler<SetTableActiveCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetTableActiveCommand(request.TenantId, tableId, false, audit), ct)).ToHttp()))
            .RequirePermission("live.tables:deactivate")
            .ProducesNoContentCommand();

        api.MapPost("/tables/{tableId:guid}/activate", async (Guid tableId, FloorReasonRequest body, IRequestContext request, ICommandHandler<SetTableActiveCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetTableActiveCommand(request.TenantId, tableId, true, audit), ct)).ToHttp()))
            .RequirePermission("live.tables:deactivate")
            .ProducesNoContentCommand();

        api.MapGet("/table-win", async (DateTimeOffset from, DateTimeOffset to, IRequestContext request, IQueryHandler<GetTableWinQuery, IReadOnlyList<TableWinView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetTableWinQuery(request.TenantId, from, to), ct)))
            .RequirePermission("live.table_session:view")
            .Produces<IReadOnlyList<TableWinView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/tables/{tableId:guid}/close", async (Guid tableId, CloseTableRequest body, IRequestContext request, CloseTableSessionHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new TableSessionCommand(request.TenantId, tableId, audit, 0m, body.ClosingStock), ct)).ToHttp()))
            .RequirePermission("live.table_session:close")
            .ProducesNoContentCommand();

        api.MapPost("/ratings", async (StartRatingRequest body, [FromHeader(Name = DeviceKeyHeader)] string? deviceKey, IRequestContext request, ICommandHandler<StartRatingCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new StartRatingCommand(request.TenantId, body.TableId, body.PlayerId, audit, body.Seat, body.OpeningChips ?? 0m, deviceKey), ct))
                .ToHttp(id => Results.Created($"/api/v1/floor/ratings/{id}", new CreatedId(id)))))
            .RequirePermission("live.rating:start")
            .ProducesCreatedCommand();

        api.MapPost("/ratings/seat-by-card", async (SeatByCardRequest body, [FromHeader(Name = DeviceKeyHeader)] string? deviceKey, IRequestContext request, ICommandHandler<SeatPlayerByCardCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SeatPlayerByCardCommand(request.TenantId, body.TableId, body.Seat, body.OpeningChips ?? 0m, audit, deviceKey), ct))
                .ToHttp(id => Results.Created($"/api/v1/floor/ratings/{id}", new CreatedId(id)))))
            .RequirePermission("live.rating:start")
            .ProducesCreatedCommand();

        api.MapPost("/ratings/{ratingId:guid}/hands", async (Guid ratingId, RecordHandRequest body, [FromHeader(Name = DeviceKeyHeader)] string? deviceKey, IRequestContext request, ICommandHandler<RecordHandCommand, HandRecordedView> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordHandCommand(request.TenantId, ratingId, body.RequestId, body.Bet, body.ChipDelta, audit, deviceKey), ct)).ToHttp(Results.Ok)))
            .RequirePermission("live.hands:record")
            .Produces<HandRecordedView>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/ratings/{ratingId:guid}/chips", async (Guid ratingId, ChipAdjustmentRequest body, [FromHeader(Name = DeviceKeyHeader)] string? deviceKey, IRequestContext request, ICommandHandler<RecordChipAdjustmentCommand, HandRecordedView> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordChipAdjustmentCommand(request.TenantId, ratingId, body.RequestId, body.ChipDelta, audit, deviceKey), ct)).ToHttp(Results.Ok)))
            .RequirePermission("live.hands:record")
            .Produces<HandRecordedView>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/ratings/{ratingId:guid}/finish-from-hands", async (Guid ratingId, FloorReasonRequest body, [FromHeader(Name = DeviceKeyHeader)] string? deviceKey, IRequestContext request, ICommandHandler<FinishRatingFromHandsCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new FinishRatingFromHandsCommand(request.TenantId, ratingId, audit, deviceKey), ct)).ToHttp()))
            .RequirePermission("live.rating:finish")
            .ProducesNoContentCommand();

        api.MapGet("/tables/{tableId:guid}/chips", async (Guid tableId, IRequestContext request, IQueryHandler<GetTableChipsQuery, TableChipsView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetTableChipsQuery(request.TenantId, tableId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(FloorErrors.TableNotFound))
            .RequirePermission("live.chip_tracking:view")
            .Produces<TableChipsView>(StatusCodes.Status200OK)
            .ProducesQueryProblems()
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/terminals", async (IRequestContext request, IQueryHandler<ListTerminalsQuery, IReadOnlyList<TerminalView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListTerminalsQuery(request.TenantId), ct)))
            .RequirePermission("live.devices:view")
            .Produces<IReadOnlyList<TerminalView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/terminals", async (RegisterTerminalRequest body, IRequestContext request, ICommandHandler<RegisterTerminalCommand, TerminalRegistration> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RegisterTerminalCommand(request.TenantId, body.Code, body.Kind, audit), ct))
                .ToHttp(r => Results.Created($"/api/v1/floor/terminals/{r.TerminalId}", r))))
            .RequirePermission("live.devices:register")
            .Produces<TerminalRegistration>(StatusCodes.Status201Created)
            .ProducesCommandProblems();

        api.MapPost("/terminals/{terminalId:guid}/rotate-key", async (Guid terminalId, FloorReasonRequest body, IRequestContext request, ICommandHandler<RotateTerminalKeyCommand, TerminalRegistration> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RotateTerminalKeyCommand(request.TenantId, terminalId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("live.devices:rotate")
            .Produces<TerminalRegistration>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/terminals/{terminalId:guid}/revoke", async (Guid terminalId, FloorReasonRequest body, IRequestContext request, ICommandHandler<RevokeTerminalCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RevokeTerminalCommand(request.TenantId, terminalId, audit), ct)).ToHttp()))
            .RequirePermission("live.devices:revoke")
            .ProducesNoContentCommand();

        api.MapPost("/ratings/{ratingId:guid}/finish", async (Guid ratingId, RatingValuesRequest body, IRequestContext request, ICommandHandler<FinishRatingCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new FinishRatingCommand(request.TenantId, ratingId, body.AverageBet, body.PlayerResult, audit), ct)).ToHttp()))
            .RequirePermission("live.rating:finish")
            .ProducesNoContentCommand();

        api.MapPost("/ratings/{ratingId:guid}/correct", async (Guid ratingId, RatingValuesRequest body, IRequestContext request, ICommandHandler<CorrectRatingCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CorrectRatingCommand(request.TenantId, ratingId, body.AverageBet, body.PlayerResult, audit), ct)).ToHttp()))
            .RequirePermission("live.rating:correct")
            .ProducesNoContentCommand();

        api.MapGet("/ratings/running", async (Guid? tableId, IRequestContext request, IQueryHandler<ListRunningRatingsQuery, IReadOnlyList<RunningRatingView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListRunningRatingsQuery(request.TenantId, tableId), ct)))
            .RequirePermission("live.rating:view")
            .Produces<IReadOnlyList<RunningRatingView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/players/{playerId:guid}/location", async (Guid playerId, IRequestContext request, IPlayerLocationQuery query, CancellationToken ct) =>
            await query.CurrentLocation(request.TenantId, playerId, ct) is { } location ? Results.Ok(location) : Results.NoContent())
            .RequirePermission("player.locator:view")
            .Produces<PlayerLocationDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesQueryProblems();

        api.MapPost("/dealer-assignments", async (AssignDealerRequest body, IRequestContext request, ICommandHandler<AssignDealerCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AssignDealerCommand(request.TenantId, body.AssignmentId, body.TableId, body.DealerId, body.DealerCode, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/floor/dealer-assignments/{id}", new CreatedId(id)))))
            .RequirePermission("live.dealer_rotation:assign")
            .ProducesCreatedCommand();

        api.MapPost("/dealer-assignments/{assignmentId:guid}/end", async (Guid assignmentId, FloorReasonRequest body, IRequestContext request, ICommandHandler<EndDealerAssignmentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new EndDealerAssignmentCommand(request.TenantId, assignmentId, audit), ct)).ToHttp()))
            .RequirePermission("live.dealer_rotation:end")
            .ProducesNoContentCommand();

        api.MapGet("/dealer-assignments", async (Guid? tableId, bool? openOnly, DateTimeOffset? from, DateTimeOffset? to, int? take, IRequestContext request, IQueryHandler<ListDealerAssignmentsQuery, IReadOnlyList<DealerAssignmentView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListDealerAssignmentsQuery(request.TenantId, tableId, openOnly ?? true, from, to, take ?? 100), ct)))
            .RequirePermission("live.dealer_rotation:view")
            .Produces<IReadOnlyList<DealerAssignmentView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/locations", async (Guid? tableId, IRequestContext request, IQueryHandler<ListFloorLocationsQuery, IReadOnlyList<FloorLocationView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListFloorLocationsQuery(request.TenantId, tableId), ct)))
            .RequirePermission("player.locator:view")
            .Produces<IReadOnlyList<FloorLocationView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        var slots = api.MapGroup("/slots");

        slots.MapGet("/", async (IRequestContext request, IQueryHandler<GetSlotFloorQuery, IReadOnlyList<SlotFloorRow>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetSlotFloorQuery(request.TenantId), ct)))
            .RequirePermission("slot.floor:view")
            .Produces<IReadOnlyList<SlotFloorRow>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        slots.MapGet("/{machineId:guid}", async (Guid machineId, IRequestContext request, IQueryHandler<GetSlotMachineQuery, SlotMachineView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetSlotMachineQuery(request.TenantId, machineId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(SlotErrors.MachineNotFound))
            .RequirePermission("slot.machine:view")
            .Produces<SlotMachineView>(StatusCodes.Status200OK)
            .ProducesQueryProblems()
            .ProducesProblem(StatusCodes.Status404NotFound);

        slots.MapPost("/", async (DefineSlotMachineRequest body, IRequestContext request, ICommandHandler<DefineSlotMachineCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineSlotMachineCommand(request.TenantId, body.AssetNumber, body.Area, body.Manufacturer, body.Model, body.Denomination, body.Currency, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/floor/slots/{id}", new CreatedId(id)))))
            .RequirePermission("slot.machines_setup:define")
            .ProducesCreatedCommand();

        slots.MapPost("/readings", async (MeterReadingRequest body, IRequestContext request, ICommandHandler<EnterMeterReadingCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new EnterMeterReadingCommand(
                    request.TenantId, body.AssetNumber, body.ReadAt, new MeterSnapshot(body.CoinIn, body.CoinOut, body.Jackpot, body.GamesPlayed),
                    body.IsReset, body.Note, body.Reference, audit), ct)).ToHttp()))
            .RequirePermission("slot.manual_entry:enter")
            .ProducesNoContentCommand();

        slots.MapPost("/readings/import", async (ImportRequest body, IRequestContext request, ICommandHandler<ImportMeterReadingsCommand, ImportReport> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ImportMeterReadingsCommand(request.TenantId, body.Csv, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("slot.manual_entry:import")
            .Produces<ImportReport>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        return app;
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
