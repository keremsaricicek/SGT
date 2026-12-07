using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Slot.Application.Alerts;
using Sgt.Modules.Slot.Application.Corrections;
using Sgt.Modules.Slot.Application.Incidents;
using Sgt.Modules.Slot.Application.Machines;
using Sgt.Modules.Slot.Application.Meters;
using Sgt.Modules.Slot.Application.Performance;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Api;

public sealed record DefineMachineRequest(
    string AssetNumber, string Location, string Brand, string Model, decimal Denomination, string Currency, decimal TheoreticalHoldPercent, string ReasonCode);

/// <summary>Sayaçlar birikimlidir. Reference istemci idempotency anahtarıdır; Drop (kasa nakit sayacı) boşsa 0.</summary>
public sealed record ReadingRequest(
    string AssetNumber, DateTimeOffset ReadAt, decimal CoinIn, decimal CoinOut, decimal Jackpot, long GamesPlayed, string Reference,
    string? ReasonCode, decimal? Drop = null, bool IsReset = false, string? Note = null);

/// <summary>CSV başlığı: asset_number,read_at,coin_in,coin_out,jackpot,games_played[,drop,reference,reset,note].</summary>
public sealed record ImportReadingsRequest(string Csv, string ReasonCode);

/// <summary>Fark değerleri eksi olabilir (geriye sayım düzeltmesi). Reference idempotency anahtarıdır.</summary>
public sealed record SlotAdjustmentRequest(
    string AssetNumber, DateOnly BusinessDate, decimal CoinIn, decimal CoinOut, decimal Jackpot, long GamesPlayed, string Note, string Reference, string ReasonCode,
    decimal? Drop = null);

public sealed record OpenIncidentRequest(string AssetNumber, IncidentKind Kind, string Description, string Reference, string ReasonCode);

public sealed record CloseIncidentRequest(string Resolution, string ReasonCode);

/// <summary>Makinenin son okuma durumunu düzeltme isteği (dört göz). Reference idempotency anahtarıdır.</summary>
public sealed record StateCorrectionRequest(
    string AssetNumber, DateTimeOffset NewLastReadAt, decimal CoinIn, decimal CoinOut, decimal Jackpot, long GamesPlayed, string Note, string Reference, string ReasonCode,
    decimal? Drop = null, bool SupersedesReadings = false);

public sealed record DecideCorrectionRequest(bool Approve, string ReasonCode);

public sealed record SlotReasonRequest(string ReasonCode);

public static class SlotEndpoints
{
    private const string DeviceReason = "DEVICE_INGEST";

    public static IEndpointRouteBuilder MapSlotEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/slot").RequireAuthorization(SgtClaims.Policy).WithTags("Slot");

        api.MapGet("/machines", async (int? skip, int? take, IRequestContext request, IQueryHandler<ListMachinesQuery, IReadOnlyList<MachineSummary>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListMachinesQuery(request.TenantId, skip ?? 0, take ?? 100), ct)))
            .RequirePermission("slot.inventory:view")
            .Produces<IReadOnlyList<MachineSummary>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/machines/{machineId:guid}", async (Guid machineId, IRequestContext request, IQueryHandler<GetMachineQuery, MachineDetail?> handler, CancellationToken ct) =>
            await handler.Handle(new GetMachineQuery(request.TenantId, machineId), ct) is { } detail ? Results.Ok(detail) : ResultHttpExtensions.Problem(SlotErrors.MachineNotFound))
            .RequirePermission("slot.inventory:view")
            .Produces<MachineDetail>(StatusCodes.Status200OK)
            .ProducesQueryProblems()
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapPost("/machines", async (DefineMachineRequest body, IRequestContext request, ICommandHandler<DefineMachineCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineMachineCommand(
                    request.TenantId, body.AssetNumber, body.Location, body.Brand, body.Model, body.Denomination, body.Currency, body.TheoreticalHoldPercent, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/machines/{id}", new CreatedId(id)))))
            .RequirePermission("slot.inventory:define")
            .ProducesCreatedCommand();

        api.MapPost("/readings", async (ReadingRequest body, IRequestContext request, ICommandHandler<EnterReadingCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new EnterReadingCommand(
                    request.TenantId, body.AssetNumber, body.ReadAt, ToMeters(body), body.IsReset, body.Note, body.Reference, audit), ct)).ToHttp()))
            .RequirePermission("slot.meters:enter")
            .ProducesNoContentCommand();

        api.MapPost("/readings/device", async (ReadingRequest body, IRequestContext request, ICommandHandler<IngestDeviceReadingCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode ?? DeviceReason, request, async audit =>
                (await handler.Handle(new IngestDeviceReadingCommand(
                    request.TenantId, body.AssetNumber, body.ReadAt, ToMeters(body), body.IsReset, body.Note, body.Reference, audit), ct)).ToHttp()))
            .RequirePermission("slot.meters:ingest")
            .ProducesNoContentCommand();

        api.MapPost("/readings/import", async (ImportReadingsRequest body, IRequestContext request, ICommandHandler<ImportReadingsCommand, ImportReport> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ImportReadingsCommand(request.TenantId, body.Csv, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("slot.meters:import")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(ImportRequestMaxBytes))
            .Produces<ImportReport>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/adjustments", async (SlotAdjustmentRequest body, IRequestContext request, ICommandHandler<RecordAdjustmentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordAdjustmentCommand(
                    request.TenantId, body.AssetNumber, body.BusinessDate,
                    new SlotMeters(body.CoinIn, body.CoinOut, body.Jackpot, body.GamesPlayed, body.Drop ?? 0), body.Note, body.Reference, audit), ct)).ToHttp()))
            .RequirePermission("slot.meters:adjust")
            .ProducesNoContentCommand();

        api.MapPost("/state-corrections", async (StateCorrectionRequest body, IRequestContext request, ICommandHandler<RequestStateCorrectionCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestStateCorrectionCommand(
                    request.TenantId, body.AssetNumber, body.NewLastReadAt,
                    new SlotMeters(body.CoinIn, body.CoinOut, body.Jackpot, body.GamesPlayed, body.Drop ?? 0), body.Note, body.Reference, audit, body.SupersedesReadings), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/state-corrections/{id}", new CreatedId(id)))))
            .RequirePermission("slot.inventory:request_correction")
            .ProducesCreatedCommand();

        api.MapGet("/state-corrections", async (int? take, IRequestContext request, IQueryHandler<ListStateCorrectionsQuery, IReadOnlyList<StateCorrectionView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListStateCorrectionsQuery(request.TenantId, take ?? 100), ct)))
            .RequirePermission("slot.inventory:view")
            .Produces<IReadOnlyList<StateCorrectionView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/state-corrections/{correctionId:guid}/decide", async (Guid correctionId, DecideCorrectionRequest body, IRequestContext request, ICommandHandler<DecideStateCorrectionCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideStateCorrectionCommand(request.TenantId, correctionId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("slot.inventory:approve_correction")
            .ProducesNoContentCommand();

        api.MapGet("/performance", async (DateOnly from, DateOnly to, Guid? machineId, IRequestContext request, IQueryHandler<GetPerformanceQuery, Result<PerformanceReport>> handler, CancellationToken ct) =>
            (await handler.Handle(new GetPerformanceQuery(request.TenantId, from, to, machineId), ct)).ToHttp(Results.Ok))
            .RequirePermission("slot.performance:view")
            .Produces<PerformanceReport>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/incidents", async (Guid? machineId, bool? openOnly, int? take, IRequestContext request, IQueryHandler<ListIncidentsQuery, IReadOnlyList<IncidentView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListIncidentsQuery(request.TenantId, machineId, openOnly ?? false, take ?? 100), ct)))
            .RequirePermission("slot.maintenance:view")
            .Produces<IReadOnlyList<IncidentView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/incidents", async (OpenIncidentRequest body, IRequestContext request, ICommandHandler<OpenIncidentCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new OpenIncidentCommand(request.TenantId, body.AssetNumber, body.Kind, body.Description, body.Reference, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/incidents/{id}", new CreatedId(id)))))
            .RequirePermission("slot.maintenance:open")
            .ProducesCreatedCommand();

        api.MapPost("/incidents/{incidentId:guid}/close", async (Guid incidentId, CloseIncidentRequest body, IRequestContext request, ICommandHandler<CloseIncidentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CloseIncidentCommand(request.TenantId, incidentId, body.Resolution, audit), ct)).ToHttp()))
            .RequirePermission("slot.maintenance:close")
            .ProducesNoContentCommand();

        api.MapGet("/alerts", async (bool? openOnly, int? take, IRequestContext request, IQueryHandler<ListAlertsQuery, IReadOnlyList<AlertView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListAlertsQuery(request.TenantId, openOnly ?? true, take ?? 100), ct)))
            .RequirePermission("slot.alerts:view")
            .Produces<IReadOnlyList<AlertView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/alerts/{alertId:guid}/acknowledge", async (Guid alertId, SlotReasonRequest body, IRequestContext request, ICommandHandler<AcknowledgeAlertCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AcknowledgeAlertCommand(request.TenantId, alertId, audit), ct)).ToHttp()))
            .RequirePermission("slot.alerts:acknowledge")
            .ProducesNoContentCommand();

        api.MapSlotOpsEndpoints();
        api.MapSlotProgressiveEndpoints();
        return app;
    }

    /// <summary>İçe aktarma gövdesi üst sınırı: CSV sınırı (4 MiB) + JSON kaçış payı; aşımı Kestrel 413 ile keser.</summary>
    private const long ImportRequestMaxBytes = 6 * 1024 * 1024;

    private static SlotMeters ToMeters(ReadingRequest body) => new(body.CoinIn, body.CoinOut, body.Jackpot, body.GamesPlayed, body.Drop ?? 0);

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
