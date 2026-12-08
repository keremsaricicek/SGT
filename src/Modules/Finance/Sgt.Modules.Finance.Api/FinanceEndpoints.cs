using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Printing;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.Treasury;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

public sealed record OpenShiftRequest(IReadOnlyList<DrawerAmount> Opening, string ReasonCode);

/// <summary>TransactionId: istemcinin her işlem için ürettiği idempotency anahtarı (KK5).</summary>
public sealed record CageRequest(Guid TransactionId, Guid PlayerId, decimal Amount, string Currency, string ReasonCode);

public sealed record AdjustmentRequest(Guid TransactionId, string Note, string ReasonCode);

public sealed record AdjustmentDecisionRequest(bool Approve, string ReasonCode);

public sealed record ReceiptLineRequest(string Description, decimal Amount, string Currency);

/// <summary>PayerName isteğe bağlı kısa ad/rumuz (kişisel veri: kimlik numarası, adres vb. yazılmaz). Makbuz yalnız basılır, kaydedilmez.</summary>
public sealed record ReceiptRequest(string ReceiptNo, string? PayerName, IReadOnlyList<ReceiptLineRequest> Lines);

public sealed record CloseShiftRequest(IReadOnlyList<DrawerAmount> Counted, string? Note, string ReasonCode);

/// <summary>RequestId: istemcinin ürettiği idempotency anahtarı (Spec 015 KK6). Note kişisel veri içermez.</summary>
public sealed record VaultExternalRequest(Guid RequestId, IReadOnlyList<DrawerAmount> Lines, string? Note, string ReasonCode);

public sealed record VaultTransferRequest(Guid RequestId, Guid ShiftId, IReadOnlyList<DrawerAmount> Lines, string? Note, string ReasonCode);

public sealed record VaultDecisionRequest(bool Approve, string ReasonCode);

/// <summary>Kasa ekranları (Spec 006). Para hareketi uçları insan uzman finans onayına tabidir.</summary>
public static class FinanceEndpoints
{
    public static IEndpointRouteBuilder MapFinanceEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/cage/shifts").RequireAuthorization(SgtClaims.Policy).WithTags("Cage");

        api.MapPost("/", async (OpenShiftRequest body, IRequestContext request, ICommandHandler<OpenShiftCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new OpenShiftCommand(request.TenantId, body.Opening, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/cage/shifts/{id}", new CreatedId(id)))))
            .RequirePermission("cage.shift:open")
            .ProducesCreatedCommand();

        api.MapGet("/{shiftId:guid}", async (Guid shiftId, IRequestContext request, IQueryHandler<GetShiftSummaryQuery, ShiftSummary?> handler, CancellationToken ct) =>
            await handler.Handle(new GetShiftSummaryQuery(request.TenantId, shiftId), ct) is { } summary
                ? Results.Ok(summary)
                : ResultHttpExtensions.Problem(FinanceErrors.ShiftNotFound))
            .RequirePermission("cage.summary:view")
            .Produces<ShiftSummary>(StatusCodes.Status200OK)
            .ProducesQueryProblems()
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Vardiya fişi (PDF, 80 mm): kapalı vardiyada sayım farkları, açıkta beklenen bakiyeler. lang=tr|en.
        api.MapGet("/{shiftId:guid}/slip.pdf", async (Guid shiftId, string? lang, IRequestContext request, IQueryHandler<GetShiftSummaryQuery, ShiftSummary?> handler, IPdfRenderer renderer, IPermissionChecker permissions, CancellationToken ct) =>
            await handler.Handle(new GetShiftSummaryQuery(request.TenantId, shiftId), ct) is not { } summary
                ? ResultHttpExtensions.Problem(FinanceErrors.ShiftNotFound)
                : summary.CashierId != request.UserId.Value && !await permissions.HasPermission(request.TenantId, request.UserId, "cage.summary:view", ct)
                    ? Results.StatusCode(StatusCodes.Status403Forbidden) // başkasının vardiyası: özet izni gerekir (kardeş uçla eşit)
                    : Results.File(renderer.Render(ShiftSlipTemplate.Build(summary, lang)), "application/pdf", $"vardiya-{shiftId:N}.pdf"))
            .RequirePermission("cage.shift:print")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesQueryProblems()
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Genel makbuz (PDF, 80 mm). Para birimi başına toplam; düzenleyen = isteği yapan kullanıcının kısa kimliği.
        app.MapPost("/api/v1/cage/receipts.pdf", (ReceiptRequest body, string? lang, IRequestContext request, IPdfRenderer renderer, IClock clock) =>
        {
            var lines = new List<ReceiptLine>();
            foreach (var l in body.Lines ?? [])
            {
                if (l is null || l.Amount <= 0 || decimal.Round(l.Amount, 2) != l.Amount || !SupportedCurrencies.IsSupported(l.Currency))
                {
                    return ResultHttpExtensions.Problem(ReceiptTemplate.Invalid);
                }

                lines.Add(new ReceiptLine(l.Description, Money.Of(l.Amount, l.Currency)));
            }

            var doc = ReceiptTemplate.Build(new ReceiptData(body.ReceiptNo, clock.UtcNow, request.UserId.Value.ToString("N")[..8].ToUpperInvariant(), body.PayerName, lines), lang);
            return doc.IsFailure ? ResultHttpExtensions.Problem(doc.Error) : Results.File(renderer.Render(doc.Value), "application/pdf", $"makbuz-{body.ReceiptNo.Trim()}.pdf");
        }).RequireAuthorization(SgtClaims.Policy).WithTags("Cage")
            .RequirePermission("cage.receipt:print")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesCommandProblems();

        api.MapGet("/", async (string? status, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext request, IQueryHandler<ListShiftsQuery, Result<ShiftListPage>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListShiftsQuery(request.TenantId, status, beforeAt, beforeId, take ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("cage.shift:view")
            .Produces<ShiftListPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/mine", async (IRequestContext request, IQueryHandler<GetMyOpenShiftQuery, Guid?> handler, CancellationToken ct) =>
            await handler.Handle(new GetMyOpenShiftQuery(request.TenantId, request.UserId), ct) is { } id ? Results.Ok(new CreatedId(id)) : Results.NoContent())
            .RequirePermission("cage.shift:view")
            .Produces<CreatedId>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesQueryProblems();

        api.MapPost("/{shiftId:guid}/chip-sales", async (Guid shiftId, CageRequest body, IRequestContext request, SellChipsHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ChipCommand(request.TenantId, shiftId, body.TransactionId, body.PlayerId, body.Amount, body.Currency, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("cage.chips:sell")
            .Produces<CageTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{shiftId:guid}/chip-redemptions", async (Guid shiftId, CageRequest body, IRequestContext request, RedeemChipsHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ChipCommand(request.TenantId, shiftId, body.TransactionId, body.PlayerId, body.Amount, body.Currency, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("cage.chips:redeem")
            .Produces<CageTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{shiftId:guid}/exchanges/foreign-to-base", async (Guid shiftId, CageRequest body, IRequestContext request, ExchangeForeignToBaseHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ExchangeCommand(request.TenantId, shiftId, body.TransactionId, body.PlayerId, body.Amount, body.Currency, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("cage.exchange:exchange")
            .Produces<CageTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{shiftId:guid}/exchanges/base-to-foreign", async (Guid shiftId, CageRequest body, IRequestContext request, ExchangeBaseToForeignHandler handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ExchangeCommand(request.TenantId, shiftId, body.TransactionId, body.PlayerId, body.Amount, body.Currency, audit), ct))
                .ToHttp(Results.Ok)))
            .RequirePermission("cage.exchange:exchange")
            .Produces<CageTransactionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{shiftId:guid}/close", async (Guid shiftId, CloseShiftRequest body, IRequestContext request, ICommandHandler<CloseShiftCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CloseShiftCommand(request.TenantId, shiftId, body.Counted, body.Note, audit), ct)).ToHttp()))
            .RequirePermission("cage.shift:close")
            .ProducesNoContentCommand();

        api.MapPost("/{shiftId:guid}/adjustments", async (Guid shiftId, AdjustmentRequest body, IRequestContext request, ICommandHandler<RequestCageAdjustmentCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestCageAdjustmentCommand(request.TenantId, shiftId, body.TransactionId, body.Note, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/cage/adjustments/{id}", new CreatedId(id)))))
            .RequirePermission("cage.adjustment:request")
            .ProducesCreatedCommand();

        app.MapPost("/api/v1/cage/adjustments/{requestId:guid}/decision", async (Guid requestId, AdjustmentDecisionRequest body, IRequestContext request, ICommandHandler<DecideCageAdjustmentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideCageAdjustmentCommand(request.TenantId, requestId, body.Approve, audit), ct)).ToHttp()))
            .RequireAuthorization(SgtClaims.Policy)
            .RequirePermission("cage.adjustment:approve")
            .WithTags("Cage")
            .ProducesNoContentCommand();

        MapVault(app);
        app.MapPlayerAccountEndpoints();
        app.MapMarkerEndpoints();
        app.MapCryptoEndpoints();
        app.MapCashCompEndpoints();
        app.MapFbCashEndpoints();
        app.MapStaffPayoutEndpoints();
        app.MapHandpayPayoutEndpoints();
        app.MapTitoPayoutEndpoints();
        app.MapHotelCashEndpoints();
        app.MapPromoCashEndpoints();
        app.MapTableOpsEndpoints();
        app.MapSettingsEndpoints();
        return app;
    }

    private static readonly VaultOperationKind[] ExternalKinds = [VaultOperationKind.ExternalIn, VaultOperationKind.ExternalOut];
    private static readonly VaultOperationKind[] TransferKinds = [VaultOperationKind.DrawerIssue, VaultOperationKind.DrawerReturn];
    private static readonly VaultOperationKind[] CountKinds = [VaultOperationKind.Count];

    // Ana kasa (Spec 015) ve çekmece devri (Spec 016): her işlem istek + ikinci kişinin kararıdır.
    private static void MapVault(IEndpointRouteBuilder app)
    {
        var vault = app.MapGroup("/api/v1/vault").RequireAuthorization(SgtClaims.Policy).WithTags("Vault");

        vault.MapGet("/stock", async (IRequestContext request, IQueryHandler<GetVaultStockQuery, VaultStock> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetVaultStockQuery(request.TenantId), ct)))
            .RequirePermission("vault.stock:view")
            .Produces<VaultStock>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        vault.MapGet("/consistency", async (IRequestContext request, IQueryHandler<GetVaultConsistencyQuery, VaultConsistency> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetVaultConsistencyQuery(request.TenantId), ct)))
            .RequirePermission("vault.stock:view")
            .Produces<VaultConsistency>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        vault.MapGet("/operations", async (string? status, string? kind, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListVaultOperationsQuery, VaultOperationPage> handler, CancellationToken ct) =>
            ParseFilter(status, kind, out var st, out var k)
                ? Results.Ok(await handler.Handle(new ListVaultOperationsQuery(request.TenantId, st, k, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum veya tür filtresi."))
            .RequirePermission("vault.stock:view")
            .Produces<VaultOperationPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        MapRequest(vault, "/external-in", "vault.external:request", VaultOperationKind.ExternalIn);
        MapRequest(vault, "/external-out", "vault.external:request", VaultOperationKind.ExternalOut);
        MapRequest(vault, "/counts", "vault.count:request", VaultOperationKind.Count);
        MapTransfer(vault, "/transfers/issues", VaultOperationKind.DrawerIssue);
        MapTransfer(vault, "/transfers/returns", VaultOperationKind.DrawerReturn);
        MapDecision(vault, "/external/{operationId:guid}/decision", "vault.external:approve", ExternalKinds);
        MapDecision(vault, "/transfers/{operationId:guid}/decision", "vault.transfer:approve", TransferKinds);
        MapDecision(vault, "/counts/{operationId:guid}/decision", "vault.count:approve", CountKinds);
    }

    private static bool ParseFilter(string? status, string? kind, out DecisionStatus? parsedStatus, out VaultOperationKind? parsedKind)
    {
        parsedStatus = null;
        parsedKind = null;
        if (status is not null)
        {
            if (!Enum.TryParse<DecisionStatus>(status, true, out var st) || !Enum.IsDefined(st))
            {
                return false;
            }

            parsedStatus = st;
        }

        if (kind is not null)
        {
            if (!Enum.TryParse<VaultOperationKind>(kind, true, out var k) || !Enum.IsDefined(k))
            {
                return false;
            }

            parsedKind = k;
        }

        return true;
    }

    private static void MapRequest(RouteGroupBuilder group, string path, string permission, VaultOperationKind kind) =>
        group.MapPost(path, async (VaultExternalRequest body, IRequestContext request, ICommandHandler<RequestVaultOperationCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestVaultOperationCommand(request.TenantId, body.RequestId, kind, null, body.Lines, body.Note, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/vault/operations", new CreatedId(id)))))
            .RequirePermission(permission)
            .ProducesCreatedCommand();

    private static void MapTransfer(RouteGroupBuilder group, string path, VaultOperationKind kind) =>
        group.MapPost(path, async (VaultTransferRequest body, IRequestContext request, ICommandHandler<RequestVaultOperationCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestVaultOperationCommand(request.TenantId, body.RequestId, kind, body.ShiftId, body.Lines, body.Note, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/vault/operations", new CreatedId(id)))))
            .RequirePermission("vault.transfer:request")
            .ProducesCreatedCommand();

    private static void MapDecision(RouteGroupBuilder group, string path, string permission, VaultOperationKind[] kinds) =>
        group.MapPost(path, async (Guid operationId, VaultDecisionRequest body, IRequestContext request, ICommandHandler<DecideVaultOperationCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideVaultOperationCommand(request.TenantId, operationId, body.Approve, kinds, audit), ct)).ToHttp()))
            .RequirePermission(permission)
            .ProducesNoContentCommand();

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
