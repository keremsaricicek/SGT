using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Loyalty.Application.Promotions;
using Sgt.Modules.Loyalty.Application.Tournaments;

namespace Sgt.Modules.Loyalty.Api;

/// <summary>PromotionId idempotency anahtarıdır. Ad serbest metindir: kişisel/sağlık verisi yazılmaz.</summary>
public sealed record DefinePromotionRequest(
    Guid PromotionId, string Code, string Name, decimal Value, string Currency, DateTimeOffset ValidUntil, int TotalLimit, int PerPlayerLimit, string ReasonCode);

public sealed record PromotionActiveRequest(bool Active, string ReasonCode);

/// <summary>CouponId idempotency anahtarıdır; kod sunucuda üretilir.</summary>
public sealed record IssueCouponRequest(Guid CouponId, Guid PlayerId, string ReasonCode);

/// <summary>RedeemRequestId idempotency anahtarıdır.</summary>
public sealed record RedeemCouponRequest(Guid RedeemRequestId, string Code, string ReasonCode);

public sealed record PromoReasonRequest(string ReasonCode);

public sealed record PromoDecisionRequest(bool Approve, string ReasonCode);

/// <summary>PrizePercents: 1., 2., 3. yer yüzdeleri (toplam ≤ 100). Ad serbest metindir.</summary>
public sealed record DefineTournamentRequest(Guid TournamentId, string Name, decimal EntryFee, string Currency, int MaxPlayers, IReadOnlyList<decimal> PrizePercents, string ReasonCode);

/// <summary>RegistrationId idempotency anahtarıdır.</summary>
public sealed record RegisterTournamentRequest(Guid RegistrationId, Guid PlayerId, string ReasonCode);

public sealed record WithdrawTournamentRequest(Guid PlayerId, string ReasonCode);

public sealed record TournamentScoreRequest(Guid PlayerId, decimal Score, string ReasonCode);

/// <summary>Promosyon/free play (Spec 077) ve turnuva (Spec 078) uçları.</summary>
public static class LoyaltyPromoEndpoints
{
    public static void MapPromoEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/promotions", async (int? take, IRequestContext request, IQueryHandler<ListPromotionsQuery, IReadOnlyList<PromotionView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListPromotionsQuery(request.TenantId, take ?? 100), ct)))
            .RequirePermission("loyalty.promotions:view")
            .Produces<IReadOnlyList<PromotionView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/promotions", async (DefinePromotionRequest body, IRequestContext request, ICommandHandler<DefinePromotionCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefinePromotionCommand(
                    request.TenantId, body.PromotionId, body.Code, body.Name, body.Value, body.Currency, body.ValidUntil, body.TotalLimit, body.PerPlayerLimit, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/loyalty/promotions/{id}", new CreatedId(id)))))
            .RequirePermission("loyalty.promotions:define")
            .ProducesCreatedCommand();

        api.MapPost("/promotions/{promotionId:guid}/decision", async (Guid promotionId, PromoDecisionRequest body, IRequestContext request, ICommandHandler<DecidePromotionCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecidePromotionCommand(request.TenantId, promotionId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.promotions:approve")
            .ProducesNoContentCommand();

        api.MapPost("/promotions/{promotionId:guid}/active", async (Guid promotionId, PromotionActiveRequest body, IRequestContext request, ICommandHandler<SetPromotionActiveCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetPromotionActiveCommand(request.TenantId, promotionId, body.Active, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.promotions:define")
            .ProducesNoContentCommand();

        api.MapPost("/promotions/{promotionId:guid}/coupons", async (Guid promotionId, IssueCouponRequest body, IRequestContext request, ICommandHandler<IssueCouponCommand, IssuedCoupon> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new IssueCouponCommand(request.TenantId, body.CouponId, promotionId, body.PlayerId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("loyalty.promotions:issue")
            .Produces<IssuedCoupon>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/coupons", async (Guid? playerId, string? status, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext request, IQueryHandler<ListCouponsQuery, CouponPage> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListCouponsQuery(request.TenantId, playerId, status, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("loyalty.promotions:view")
            .Produces<CouponPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/coupons/redeem", async (RedeemCouponRequest body, IRequestContext request, ICommandHandler<RedeemCouponCommand, RedeemedCoupon> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RedeemCouponCommand(request.TenantId, body.RedeemRequestId, body.Code, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("loyalty.promotions:redeem")
            .Produces<RedeemedCoupon>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/coupons/{couponId:guid}/void", async (Guid couponId, PromoReasonRequest body, IRequestContext request, ICommandHandler<VoidCouponCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new VoidCouponCommand(request.TenantId, couponId, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.promotions:void")
            .ProducesNoContentCommand();

        api.MapPost("/coupons/{couponId:guid}/decide", async (Guid couponId, PromoDecisionRequest body, IRequestContext request, ICommandHandler<DecideCouponCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideCouponCommand(request.TenantId, couponId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.promotions:approve")
            .ProducesNoContentCommand();

        MapTournaments(api);
    }

    private static void MapTournaments(RouteGroupBuilder api)
    {
        api.MapGet("/tournaments", async (string? status, int? take, IRequestContext request, IQueryHandler<ListTournamentsQuery, IReadOnlyList<TournamentView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListTournamentsQuery(request.TenantId, status, take ?? 100), ct)))
            .RequirePermission("loyalty.tournaments:view")
            .Produces<IReadOnlyList<TournamentView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/tournaments", async (DefineTournamentRequest body, IRequestContext request, ICommandHandler<DefineTournamentCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineTournamentCommand(request.TenantId, body.TournamentId, body.Name, body.EntryFee, body.Currency, body.MaxPlayers, body.PrizePercents, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/loyalty/tournaments/{id}", new CreatedId(id)))))
            .RequirePermission("loyalty.tournaments:define")
            .ProducesCreatedCommand();

        api.MapPost("/tournaments/{tournamentId:guid}/registrations", async (Guid tournamentId, RegisterTournamentRequest body, IRequestContext request, ICommandHandler<RegisterTournamentCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RegisterTournamentCommand(request.TenantId, tournamentId, body.RegistrationId, body.PlayerId, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/loyalty/tournaments/{tournamentId}/registrations/{id}", new CreatedId(id)))))
            .RequirePermission("loyalty.tournaments:register")
            .ProducesCreatedCommand();

        api.MapPost("/tournaments/{tournamentId:guid}/withdrawals", async (Guid tournamentId, WithdrawTournamentRequest body, IRequestContext request, ICommandHandler<WithdrawTournamentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new WithdrawTournamentCommand(request.TenantId, tournamentId, body.PlayerId, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.tournaments:withdraw")
            .ProducesNoContentCommand();

        api.MapPost("/tournaments/{tournamentId:guid}/start", async (Guid tournamentId, PromoReasonRequest body, IRequestContext request, ICommandHandler<StartTournamentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new StartTournamentCommand(request.TenantId, tournamentId, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.tournaments:score")
            .ProducesNoContentCommand();

        api.MapPost("/tournaments/{tournamentId:guid}/scores", async (Guid tournamentId, TournamentScoreRequest body, IRequestContext request, ICommandHandler<SetScoreCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetScoreCommand(request.TenantId, tournamentId, body.PlayerId, body.Score, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.tournaments:score")
            .ProducesNoContentCommand();

        api.MapGet("/tournaments/{tournamentId:guid}/standings", async (Guid tournamentId, IRequestContext request, IQueryHandler<StandingsQuery, Result<IReadOnlyList<StandingView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new StandingsQuery(request.TenantId, tournamentId), ct)).ToHttp(Results.Ok))
            .RequirePermission("loyalty.tournaments:view")
            .Produces<IReadOnlyList<StandingView>>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/tournaments/{tournamentId:guid}/finish-requests", async (Guid tournamentId, PromoReasonRequest body, IRequestContext request, ICommandHandler<RequestFinishCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestFinishCommand(request.TenantId, tournamentId, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.tournaments:score")
            .ProducesNoContentCommand();

        api.MapPost("/tournaments/{tournamentId:guid}/finish-decision", async (Guid tournamentId, PromoDecisionRequest body, IRequestContext request, ICommandHandler<DecideFinishCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideFinishCommand(request.TenantId, tournamentId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.tournaments:approve_prizes")
            .ProducesNoContentCommand();
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
