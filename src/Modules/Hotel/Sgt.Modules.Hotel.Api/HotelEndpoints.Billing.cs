using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Hotel.Application.Billing;
using Sgt.Modules.Hotel.Application.CityLedger;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Application.Setup;

namespace Sgt.Modules.Hotel.Api;

/// <summary>Oda tipi düzenleme (Spec 063): yalnız ad ve azami kişi.</summary>
public sealed record UpdateRoomTypeRequest(string Name, int MaxOccupancy, string ReasonCode);

public sealed record UpdateRoomRequest(string Number, int Floor, string ReasonCode);

public sealed record SetActiveRequest(bool Active, string ReasonCode);

/// <summary>RatePlanId idempotency anahtarı. BaseRate KDV dahil (brüt) gecelik tutar; para birimi oda tipininkidir.</summary>
public sealed record DefineRatePlanRequest(Guid RatePlanId, Guid RoomTypeId, string Code, string Name, decimal BaseRate, int MinNights, string ReasonCode);

/// <summary>SeasonId idempotency anahtarı. Aralık [From, To): son gün hariç. CTA/CTD: girişe/çıkışa kapalı.</summary>
public sealed record AddRateSeasonRequest(Guid SeasonId, DateOnly From, DateOnly To, decimal Rate, int MinNights, bool ClosedToArrival, bool ClosedToDeparture, string ReasonCode);

public sealed record RunNightAuditRequest(DateOnly BusinessDate, string ReasonCode);

/// <summary>RunAt yerel saat "HH:mm" (boşsa mevcut saat korunur; varsayılan 03:00). Enabled=false: zamanlayıcı hiçbir şey çalıştırmaz.</summary>
public sealed record NightAuditScheduleRequest(bool Enabled, string? RunAt, string ReasonCode);

/// <summary>InvoiceId idempotency anahtarı. BillToName/BillToTaxNo serbest metin (kişisel veri olabilir).</summary>
public sealed record IssueInvoiceRequest(Guid InvoiceId, string BillToName, string? BillToTaxNo, string ReasonCode);

public sealed record IssueReceiptRequest(Guid InvoiceId, string? BillToName, string ReasonCode);

/// <summary>FolioId idempotency anahtarıdır; Label serbest metin (kişisel veri yazılmaz).</summary>
public sealed record OpenSplitFolioRequest(Guid FolioId, string Label, string ReasonCode);

/// <summary>TransferId idempotency anahtarıdır.</summary>
public sealed record TransferChargeRequest(Guid TransferId, Guid EntryId, Guid ToFolioId, string ReasonCode);

/// <summary>AccountId idempotency anahtarıdır. Name şirket unvanıdır.</summary>
public sealed record DefineCityLedgerAccountRequest(Guid AccountId, string Code, string Name, string Currency, string ReasonCode);

/// <summary>EntryId idempotency anahtarıdır.</summary>
public sealed record TransferToCityLedgerRequest(Guid AccountId, Guid EntryId, string ReasonCode);

public sealed record TransferToCityLedgerResult(decimal Amount);

/// <summary>EntryId idempotency anahtarıdır. Method: Card veya BankTransfer.</summary>
public sealed record SettleCityLedgerRequest(Guid EntryId, string Method, decimal Amount, string ReasonCode);

public sealed record SettleCityLedgerResult(decimal Balance);

public static partial class HotelEndpoints
{
    private static void MapBilling(RouteGroupBuilder api)
    {
        MapSetupEdits(api);
        MapRatePlans(api);
        MapNightAudit(api);
        MapNightAuditSchedule(api);
        MapInvoices(api);
        MapFolioSplit(api);
        MapCityLedger(api);
    }

    private static void MapSetupEdits(RouteGroupBuilder api)
    {
        api.MapPost("/room-types/{roomTypeId:guid}/update", async (Guid roomTypeId, UpdateRoomTypeRequest b, IRequestContext r, ICommandHandler<UpdateRoomTypeCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new UpdateRoomTypeCommand(r.TenantId, roomTypeId, b.Name, b.MaxOccupancy, a), ct)).ToHttp()))
            .RequirePermission("hotel.room_types:edit").ProducesNoContentCommand();

        api.MapPost("/room-types/{roomTypeId:guid}/active", async (Guid roomTypeId, SetActiveRequest b, IRequestContext r, ICommandHandler<SetRoomTypeActiveCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new SetRoomTypeActiveCommand(r.TenantId, roomTypeId, b.Active, a), ct)).ToHttp()))
            .RequirePermission("hotel.room_types:deactivate").ProducesNoContentCommand();

        api.MapPost("/rooms/{roomId:guid}/update", async (Guid roomId, UpdateRoomRequest b, IRequestContext r, ICommandHandler<UpdateRoomCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new UpdateRoomCommand(r.TenantId, roomId, b.Number, b.Floor, a), ct)).ToHttp()))
            .RequirePermission("hotel.rooms:edit").ProducesNoContentCommand();

        api.MapPost("/rooms/{roomId:guid}/active", async (Guid roomId, SetActiveRequest b, IRequestContext r, ICommandHandler<SetRoomActiveCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new SetRoomActiveCommand(r.TenantId, roomId, b.Active, a), ct)).ToHttp()))
            .RequirePermission("hotel.rooms:deactivate").ProducesNoContentCommand();
    }

    private static void MapRatePlans(RouteGroupBuilder api)
    {
        api.MapPost("/rate-plans", async (DefineRatePlanRequest b, IRequestContext r, ICommandHandler<DefineRatePlanCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineRatePlanCommand(r.TenantId, b.RatePlanId, b.RoomTypeId, b.Code, b.Name, b.BaseRate, b.MinNights, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/rate-plans/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.rate_plans:define").ProducesCreatedCommand();

        api.MapGet("/rate-plans", async (Guid? roomTypeId, IRequestContext r, IQueryHandler<ListRatePlansQuery, IReadOnlyList<RatePlanView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListRatePlansQuery(r.TenantId, roomTypeId), ct)))
            .RequirePermission("hotel.rate_plans:view").Produces<IReadOnlyList<RatePlanView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/rate-plans/{ratePlanId:guid}/seasons", async (Guid ratePlanId, AddRateSeasonRequest b, IRequestContext r, ICommandHandler<AddRateSeasonCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new AddRateSeasonCommand(r.TenantId, ratePlanId, b.SeasonId, b.From, b.To, b.Rate, b.MinNights, b.ClosedToArrival, b.ClosedToDeparture, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/rate-plans/{ratePlanId}/seasons/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.rate_plans:season").ProducesCreatedCommand();

        api.MapPost("/rate-plans/{ratePlanId:guid}/active", async (Guid ratePlanId, SetActiveRequest b, IRequestContext r, ICommandHandler<SetRatePlanActiveCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new SetRatePlanActiveCommand(r.TenantId, ratePlanId, b.Active, a), ct)).ToHttp()))
            .RequirePermission("hotel.rate_plans:deactivate").ProducesNoContentCommand();

        api.MapGet("/quote", async (Guid roomTypeId, Guid? ratePlanId, DateOnly arrival, DateOnly departure, IRequestContext r, IQueryHandler<QuoteStayQuery, Result<StayQuoteView>> h, CancellationToken ct) =>
            (await h.Handle(new QuoteStayQuery(r.TenantId, roomTypeId, ratePlanId, arrival, departure), ct)).ToHttp(Results.Ok))
            .RequirePermission("hotel.reservations:view").Produces<StayQuoteView>(StatusCodes.Status200OK).ProducesQueryProblems();
    }

    private static void MapNightAudit(RouteGroupBuilder api)
    {
        api.MapPost("/night-audits", async (RunNightAuditRequest b, IRequestContext r, ICommandHandler<RunNightAuditCommand, NightAuditView> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new RunNightAuditCommand(r.TenantId, b.BusinessDate, a), ct)).ToHttp(Results.Ok)))
            .RequirePermission("hotel.night_audit:run").Produces<NightAuditView>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapGet("/night-audits", async (DateOnly? before, int? take, IRequestContext r, IQueryHandler<ListNightAuditsQuery, IReadOnlyList<NightAuditView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListNightAuditsQuery(r.TenantId, before, take ?? 30), ct)))
            .RequirePermission("hotel.night_audit:view").Produces<IReadOnlyList<NightAuditView>>(StatusCodes.Status200OK).ProducesQueryProblems();
    }

    private static void MapNightAuditSchedule(RouteGroupBuilder api)
    {
        api.MapGet("/night-audit-settings", async (IRequestContext r, IQueryHandler<GetNightAuditScheduleQuery, NightAuditScheduleView> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new GetNightAuditScheduleQuery(r.TenantId), ct)))
            .RequirePermission("hotel.night_audit:view").Produces<NightAuditScheduleView>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPut("/night-audit-settings", async (NightAuditScheduleRequest b, IRequestContext r, ICommandHandler<ConfigureNightAuditScheduleCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new ConfigureNightAuditScheduleCommand(r.TenantId, b.Enabled, b.RunAt, a), ct)).ToHttp()))
            .RequirePermission("hotel.night_audit:configure").ProducesNoContentCommand();
    }

    private static void MapInvoices(RouteGroupBuilder api)
    {
        api.MapPost("/folios/{folioId:guid}/invoice", async (Guid folioId, IssueInvoiceRequest b, IRequestContext r, ICommandHandler<IssueInvoiceCommand, IssuedInvoice> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new IssueInvoiceCommand(r.TenantId, b.InvoiceId, folioId, b.BillToName, b.BillToTaxNo, a), ct)).ToHttp(Results.Ok)))
            .RequirePermission("hotel.invoices:issue").Produces<IssuedInvoice>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/folios/{folioId:guid}/payments/{entryId:guid}/receipt", async (
            Guid folioId, Guid entryId, IssueReceiptRequest b, IRequestContext r, ICommandHandler<IssueReceiptCommand, IssuedInvoice> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new IssueReceiptCommand(r.TenantId, b.InvoiceId, folioId, entryId, b.BillToName, a), ct)).ToHttp(Results.Ok)))
            .RequirePermission("hotel.invoices:issue").Produces<IssuedInvoice>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapGet("/invoices", async (Guid? folioId, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext r, IQueryHandler<ListInvoicesQuery, InvoicePage> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListInvoicesQuery(r.TenantId, folioId, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("hotel.invoices:view").Produces<InvoicePage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/invoices/{invoiceId:guid}", async (Guid invoiceId, IRequestContext r, IQueryHandler<GetInvoiceQuery, InvoiceView?> h, CancellationToken ct) =>
            await h.Handle(new GetInvoiceQuery(r.TenantId, invoiceId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(Domain.HotelErrors.InvoiceNotFound))
            .RequirePermission("hotel.invoices:view").Produces<InvoiceView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();
    }

    private static void MapFolioSplit(RouteGroupBuilder api)
    {
        api.MapPost("/reservations/{reservationId:guid}/folios", async (Guid reservationId, OpenSplitFolioRequest b, IRequestContext r, ICommandHandler<OpenSplitFolioCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new OpenSplitFolioCommand(r.TenantId, reservationId, b.FolioId, b.Label, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/folios/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.folios:split").ProducesCreatedCommand();

        api.MapGet("/reservations/{reservationId:guid}/folios", async (Guid reservationId, IRequestContext r, IQueryHandler<ListReservationFoliosQuery, IReadOnlyList<FolioSummaryView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListReservationFoliosQuery(r.TenantId, reservationId), ct)))
            .RequirePermission("hotel.folios:view").Produces<IReadOnlyList<FolioSummaryView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/folios/{folioId:guid}/transfers", async (Guid folioId, TransferChargeRequest b, IRequestContext r, ICommandHandler<TransferChargeCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TransferChargeCommand(r.TenantId, folioId, b.EntryId, b.ToFolioId, b.TransferId, a), ct)).ToHttp()))
            .RequirePermission("hotel.folios:transfer").ProducesNoContentCommand();
    }

    private static void MapCityLedger(RouteGroupBuilder api)
    {
        api.MapPost("/city-ledger/accounts", async (DefineCityLedgerAccountRequest b, IRequestContext r, ICommandHandler<DefineCityLedgerAccountCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineCityLedgerAccountCommand(r.TenantId, b.AccountId, b.Code, b.Name, b.Currency, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/city-ledger/accounts/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.city_ledger:define").ProducesCreatedCommand();

        api.MapGet("/city-ledger/accounts", async (IRequestContext r, IQueryHandler<ListCityLedgerQuery, IReadOnlyList<CityLedgerAccountView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListCityLedgerQuery(r.TenantId), ct)))
            .RequirePermission("hotel.city_ledger:view").Produces<IReadOnlyList<CityLedgerAccountView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/city-ledger/accounts/{accountId:guid}", async (Guid accountId, IRequestContext r, IQueryHandler<GetCityLedgerQuery, CityLedgerDetailView?> h, CancellationToken ct) =>
            await h.Handle(new GetCityLedgerQuery(r.TenantId, accountId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(Domain.HotelErrors.CityLedgerNotFound))
            .RequirePermission("hotel.city_ledger:view").Produces<CityLedgerDetailView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapPost("/folios/{folioId:guid}/city-ledger", async (Guid folioId, TransferToCityLedgerRequest b, IRequestContext r, ICommandHandler<TransferFolioToCityLedgerCommand, decimal> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TransferFolioToCityLedgerCommand(r.TenantId, folioId, b.AccountId, b.EntryId, a), ct))
                .ToHttp(amount => Results.Ok(new TransferToCityLedgerResult(amount)))))
            .RequirePermission("hotel.city_ledger:transfer").Produces<TransferToCityLedgerResult>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/city-ledger/accounts/{accountId:guid}/settlements", async (Guid accountId, SettleCityLedgerRequest b, IRequestContext r, ICommandHandler<SettleCityLedgerCommand, decimal> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new SettleCityLedgerCommand(r.TenantId, accountId, b.EntryId, b.Method, b.Amount, a), ct))
                .ToHttp(balance => Results.Ok(new SettleCityLedgerResult(balance)))))
            .RequirePermission("hotel.city_ledger:settle").Produces<SettleCityLedgerResult>(StatusCodes.Status200OK).ProducesCommandProblems();
    }
}
