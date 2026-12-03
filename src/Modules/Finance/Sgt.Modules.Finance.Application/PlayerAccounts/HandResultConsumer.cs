using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

/// <summary>
/// GamingFloor'un inspector el sonucunu (PlayerChipsChangedV1, Kind = Hand) oyuncu hesabının HandResult işlemine bağlar (Spec 019).
/// RequestId hem işlem kimliği (idempotency) hem tekrar tüketim anahtarıdır; inbox ikinci güvencedir. Masa stoğu, kısıtlı oyuncu, tavan ve
/// günlük eşik uyarısı <see cref="RecordHandHandler"/> ile aynıdır. İş kuralı reddi olayı dead-letter'a düşürmez: açık kayıt ve
/// <c>HandResultRejectedV1</c> denetim olayı yazılır. Geçici neden (hesapta chip yok, masa stoğu yok) "Retryable" kalır ve
/// <see cref="ReapplyHandResultHandler"/> ile yeniden uygulanır; kalıcı neden "Rejected" olur. Geçici hata (eşzamanlılık çakışması) fırlatılır, outbox yeniden dener.
/// </summary>
public sealed class HandResultConsumer(RecordHandHandler hands, IRejectedHandRepository rejected, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork, IClock clock)
    : IIntegrationEventHandler<PlayerChipsChangedV1>
{
    private const string HandlerName = nameof(HandResultConsumer);

    public async Task Handle(PlayerChipsChangedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (e.Kind != "Hand" || await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        var result = await hands.Handle(new RecordHandCommand(e.TenantId, e.RequestId, e.PlayerId, e.TableCode, e.Currency, e.ChipDelta, e.Audit, e.Bet), ct);
        if (result.IsFailure && !await rejected.Exists(e.TenantId, e.RequestId, ct))
        {
            rejected.Add(new RejectedHandResult(
                e.TenantId, e.RequestId, e.PlayerId, e.TableCode, e.Currency, e.ChipDelta, result.Error.Code, e.Audit, e.OccurredAt, clock.UtcNow, RejectedHandResult.StatusFor(result.Error.Code), e.Bet));
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}
