using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>RequestId: istemcinin ürettiği idempotency anahtarı (Spec 017 KK8).</summary>
public sealed record AccountCageRequest(Guid RequestId, Guid ShiftId, Instrument Instrument, string Currency, decimal Amount, string ReasonCode);

public sealed record PlaqueExchangeRequest(Guid RequestId, string? TableCode, string Currency, decimal Amount, string ReasonCode);

/// <summary>Delta işaretlidir: kazanç +, kayıp −.</summary>
public sealed record HandResultRequest(Guid RequestId, string? TableCode, string Currency, decimal Delta, string ReasonCode);

/// <summary>Note kişisel veya sağlık verisi içermez.</summary>
public sealed record DiscountRequest(Guid RequestId, string Currency, decimal Amount, string? Note, string ReasonCode);

public sealed record DiscountDecisionRequest(bool Approve, string ReasonCode);

public sealed record ReapplyHandRequest(string ReasonCode);

public sealed record ChipAdjustmentDecisionRequest(bool Approve, string ReasonCode);

/// <summary>Oyuncu hesabı uçları (Spec 017). Para hareketi uçları insan uzman finans onayına tabidir.</summary>
public static class PlayerAccountEndpoints
{
    public static IEndpointRouteBuilder MapPlayerAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/player-accounts").RequireAuthorization(SgtClaims.Policy).WithTags("PlayerAccounts");

        api.MapGet("/{playerId:guid}", async (Guid playerId, IRequestContext request, IQueryHandler<GetPlayerAccountQuery, PlayerAccountView> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetPlayerAccountQuery(request.TenantId, playerId), ct)))
            .RequirePermission("account.player:view")
            .Produces<PlayerAccountView>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/{playerId:guid}/transactions", async (
            Guid playerId, string? kind, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListAccountTransactionsQuery, AccountTransactionPage> handler, CancellationToken ct) =>
            ParseKind(kind, out var parsed)
                ? Results.Ok(await handler.Handle(new ListAccountTransactionsQuery(request.TenantId, playerId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz tür filtresi."))
            .RequirePermission("account.player:view")
            .Produces<AccountTransactionPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/reconciliation", async (DateOnly? from, DateOnly? to, IRequestContext request, IClock clock, IQueryHandler<GetReconciliationQuery, Application.Ports.AccountReconciliation> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetReconciliationQuery(request.TenantId, from ?? clock.LocalToday(), to ?? from ?? clock.LocalToday()), ct)))
            .RequirePermission("account.reconciliation:view")
            .Produces<Application.Ports.AccountReconciliation>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/rejected-hands", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListRejectedHandsQuery, RejectedHandPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListRejectedHandsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi (Retryable, Rejected, Applied)."))
            .RequirePermission("account.handrejects:view")
            .Produces<RejectedHandPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        // Geçici nedenle (hesapta chip yok, masa stoğu yok) reddedilmiş el sonucunu, neden giderildikten sonra yeniden uygular (Retryable → Applied).
        api.MapPost("/rejected-hands/{requestId:guid}/reapply", async (Guid requestId, ReapplyHandRequest body, IRequestContext request, ICommandHandler<ReapplyHandResultCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ReapplyHandResultCommand(request.TenantId, requestId, audit), ct)).ToHttp()))
            .RequirePermission("account.handrejects:reapply")
            .ProducesNoContentCommand();

        api.MapPost("/{playerId:guid}/buy-ins", async (Guid playerId, AccountCageRequest body, IRequestContext request, BuyInHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CageAccountCommand(request.TenantId, body.RequestId, playerId, body.ShiftId, body.Instrument, body.Currency, body.Amount, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("account.buyin:record")
            .Produces<AccountTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{playerId:guid}/cash-outs", async (Guid playerId, AccountCageRequest body, IRequestContext request, CashOutHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CageAccountCommand(request.TenantId, body.RequestId, playerId, body.ShiftId, body.Instrument, body.Currency, body.Amount, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("account.cashout:execute")
            .Produces<AccountTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{playerId:guid}/plaque-exchanges", async (Guid playerId, PlaqueExchangeRequest body, IRequestContext request, ExchangePlaqueHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ExchangePlaqueCommand(request.TenantId, body.RequestId, playerId, body.TableCode, body.Currency, body.Amount, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("account.plaque:exchange")
            .Produces<AccountTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{playerId:guid}/hands", async (Guid playerId, HandResultRequest body, IRequestContext request, RecordHandHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordHandCommand(request.TenantId, body.RequestId, playerId, body.TableCode, body.Currency, body.Delta, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("account.hand:record")
            .Produces<AccountTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{playerId:guid}/discounts", async (Guid playerId, DiscountRequest body, IRequestContext request, ICommandHandler<RequestDiscountCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestDiscountCommand(request.TenantId, body.RequestId, playerId, body.Currency, body.Amount, body.Note, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/player-accounts/{playerId}/transactions", new CreatedId(id)))))
            .RequirePermission("account.discount:request")
            .ProducesCreatedCommand();

        api.MapPost("/discounts/{transactionId:guid}/decision", async (Guid transactionId, DiscountDecisionRequest body, IRequestContext request, ICommandHandler<DecideDiscountCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideDiscountCommand(request.TenantId, transactionId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("account.discount:approve")
            .ProducesNoContentCommand();

        // Oyuncunun masaya chip getirmesi/çekmesi (GamingFloor Adjustment) olaydan dört gözlü bekleyen işlem olarak açılır; karar bu uçtadır.
        api.MapPost("/chip-adjustments/{transactionId:guid}/decision", async (Guid transactionId, ChipAdjustmentDecisionRequest body, IRequestContext request, ICommandHandler<DecideChipAdjustmentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideChipAdjustmentCommand(request.TenantId, transactionId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("account.chipadjust:approve")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool ParseStatus(string? status, out RejectedHandStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<RejectedHandStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }

    private static bool ParseKind(string? kind, out AccountTransactionKind? parsed)
    {
        parsed = null;
        if (kind is null)
        {
            return true;
        }

        if (!Enum.TryParse<AccountTransactionKind>(kind, true, out var k) || !Enum.IsDefined(k))
        {
            return false;
        }

        parsed = k;
        return true;
    }

    internal static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
