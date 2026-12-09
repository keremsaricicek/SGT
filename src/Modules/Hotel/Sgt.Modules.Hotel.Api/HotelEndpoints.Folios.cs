using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Settings;

namespace Sgt.Modules.Hotel.Api;

/// <summary>EntryId idempotency anahtarı. Kind: FoodBeverage, Spa, MeetingRoom, Laundry, Other. Açıklamaya kişisel/sağlık verisi yazılmaz.</summary>
public sealed record PostChargeRequest(Guid EntryId, string Kind, decimal Amount, string Description, string ReasonCode, Guid? FolioId = null);

/// <summary>PaymentId idempotency anahtarı. Method: Cash, Card, BankTransfer, Comp. Currency boşsa folio para birimi; farklıysa Configuration kuruyla çevrilir.</summary>
public sealed record TakePaymentRequest(Guid PaymentId, string Method, decimal Amount, string? Currency, bool IsDeposit, string ReasonCode, Guid? FolioId = null);

/// <summary>RequestId idempotency anahtarı. Note'a kişisel/sağlık verisi yazılmaz.</summary>
public sealed record RequestReversalRequest(Guid RequestId, Guid EntryId, string Note, string ReasonCode);

public sealed record ProposeTaxRateRequest(Guid ProposalId, decimal RatePercent, string ReasonCode);

public sealed record PostNightsResult(int Posted);

public static partial class HotelEndpoints
{
    static partial void MapFolios(RouteGroupBuilder api)
    {
        api.MapGet("/folios/{folioId:guid}", async (Guid folioId, IRequestContext r, IQueryHandler<GetFolioQuery, FolioView?> h, CancellationToken ct) =>
            await h.Handle(new GetFolioQuery(r.TenantId, folioId), ct) is { } view ? Results.Ok(view) : Results.NotFound())
            .RequirePermission("hotel.folios:view").Produces<FolioView>(StatusCodes.Status200OK).Produces(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapPost("/folios/{reservationId:guid}/charges", async (Guid reservationId, PostChargeRequest b, IRequestContext r, ICommandHandler<PostChargeCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new PostChargeCommand(r.TenantId, reservationId, b.EntryId, b.Kind, b.Amount, b.Description, a, b.FolioId), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/folios/{reservationId}/entries/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.folios:post").ProducesCreatedCommand();

        api.MapPost("/folios/{reservationId:guid}/nights", async (Guid reservationId, ReasonRequest b, IRequestContext r, ICommandHandler<PostNightsCommand, int> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new PostNightsCommand(r.TenantId, reservationId, a), ct)).ToHttp(n => Results.Ok(new PostNightsResult(n)))))
            .RequirePermission("hotel.folios:post_nights").Produces<PostNightsResult>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/folios/{reservationId:guid}/payments", async (Guid reservationId, TakePaymentRequest b, IRequestContext r, ICommandHandler<TakePaymentCommand, PaymentResult> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TakePaymentCommand(r.TenantId, reservationId, b.PaymentId, b.Method, b.Amount, b.Currency, b.IsDeposit, a, b.FolioId), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("hotel.payments:take").Produces<PaymentResult>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/folios/{folioId:guid}/reversals", async (Guid folioId, RequestReversalRequest b, IRequestContext r, ICommandHandler<RequestReversalCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new RequestReversalCommand(r.TenantId, folioId, b.RequestId, b.EntryId, b.Note, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/folios/{folioId}/reversals/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.folios:reverse_request").ProducesCreatedCommand();

        api.MapPost("/folios/{folioId:guid}/reversals/{requestId:guid}/decision", async (Guid folioId, Guid requestId, ReservationDecisionRequest b, IRequestContext r, ICommandHandler<DecideReversalCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DecideReversalCommand(r.TenantId, folioId, requestId, b.Approve, a), ct)).ToHttp()))
            .RequirePermission("hotel.folios:reverse_approve").ProducesNoContentCommand();

        api.MapPost("/reservations/{reservationId:guid}/check-out", async (Guid reservationId, ReasonRequest b, IRequestContext r, ICommandHandler<CheckOutCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new CheckOutCommand(r.TenantId, reservationId, a), ct)).ToHttp()))
            .RequirePermission("hotel.frontdesk:check_out").ProducesNoContentCommand();

        api.MapGet("/settings/tax", async (string? cursor, int? limit, IRequestContext r, IQueryHandler<GetTaxSettingsQuery, Result<TaxSettingsView>> h, CancellationToken ct) =>
            (await h.Handle(new GetTaxSettingsQuery(r.TenantId, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hotel.settings:view").Produces<TaxSettingsView>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/settings/tax/proposals", async (ProposeTaxRateRequest b, IRequestContext r, ICommandHandler<ProposeTaxRateCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new ProposeTaxRateCommand(r.TenantId, b.ProposalId, b.RatePercent, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/settings/tax/proposals/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.settings:propose").ProducesCreatedCommand();

        api.MapPost("/settings/tax/proposals/{proposalId:guid}/decision", async (Guid proposalId, ReservationDecisionRequest b, IRequestContext r, ICommandHandler<DecideTaxRateCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DecideTaxRateCommand(r.TenantId, proposalId, b.Approve, a), ct)).ToHttp()))
            .RequirePermission("hotel.settings:approve").ProducesNoContentCommand();
    }
}
