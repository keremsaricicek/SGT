using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.Crypto;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>
/// Kripto alımı isteği (Spec 018). RequestId idempotency anahtarıdır; Rate: 1 birim kriptonun Currency karşılığı;
/// Target Chips veya Plaque. Cüzdan adresi alınmaz.
/// </summary>
public sealed record CryptoPurchaseRequest(
    Guid RequestId, Guid PlayerId, Guid ShiftId, Instrument Target, string Network, string? TxReference, decimal CryptoAmount, decimal Rate, string Currency, string ReasonCode);

public sealed record CryptoDecisionRequest(bool Approve, string ReasonCode);

/// <summary>Kripto alımı uçları (Spec 018). Para hareketi uçları insan uzman finans onayına tabidir.</summary>
public static class CryptoEndpoints
{
    public static IEndpointRouteBuilder MapCryptoEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/crypto-purchases").RequireAuthorization(SgtClaims.Policy).WithTags("CryptoPurchases");

        api.MapGet("/", async (Guid? playerId, string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListCryptoPurchasesQuery, CryptoPurchasePage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListCryptoPurchasesQuery(request.TenantId, playerId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("crypto.purchase:view")
            .Produces<CryptoPurchasePage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/", async (CryptoPurchaseRequest body, IRequestContext request, ICommandHandler<RequestCryptoPurchaseCommand, Guid> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestCryptoPurchaseCommand(
                    request.TenantId, body.RequestId, body.PlayerId, body.ShiftId, body.Target, body.Network, body.TxReference, body.CryptoAmount, body.Rate, body.Currency, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/crypto-purchases", new CreatedId(id)))))
            .RequirePermission("crypto.purchase:request")
            .ProducesCreatedCommand();

        api.MapPost("/{purchaseId:guid}/decision", async (Guid purchaseId, CryptoDecisionRequest body, IRequestContext request, ICommandHandler<DecideCryptoPurchaseCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideCryptoPurchaseCommand(request.TenantId, purchaseId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("crypto.purchase:approve")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool ParseStatus(string? status, out DecisionStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<DecisionStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }
}
