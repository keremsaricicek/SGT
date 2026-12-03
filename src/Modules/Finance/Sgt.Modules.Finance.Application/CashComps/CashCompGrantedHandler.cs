using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Finance.Application.CashComps;

/// <summary>
/// Loyalty'nin etkinleştirdiği nakit/cashback comp'u Finance'te "bekleyen ödeme" olarak kaydeder (Spec 022 KK5).
/// Aynı olay iki kez işlenmez (inbox); aynı comp için ikinci kayıt da yazılmaz. Geçersiz olay hata fırlatır
/// (outbox yeniden dener, sonunda operatöre düşer). Kasadan fiilî ödeme açık vardiya + çekmece hareketi olarak ayrı yazılır.
/// </summary>
public sealed class CashCompGrantedHandler(ICashCompPayoutRepository payouts, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork, IClock clock)
    : IIntegrationEventHandler<CashCompGrantedV1>
{
    private const string HandlerName = nameof(CashCompGrantedHandler);

    public async Task Handle(CashCompGrantedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        if (!await payouts.Exists(e.TenantId, e.CompId, ct))
        {
            var payout = CashCompPayout.Receive(
                e.TenantId, e.CompId, e.PlayerId, e.Kind, e.Amount, e.Currency, e.TryRate, e.TryAmount, e.ApprovedBy, e.Audit, e.OccurredAt, clock.UtcNow);
            if (payout.IsFailure)
            {
                throw new InvalidOperationException($"Nakit comp {e.CompId} kaydedilemedi: {payout.Error.Code}");
            }

            payouts.Add(payout.Value);
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}
