using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Modules.Loyalty.Application.Earning;

/// <summary>
/// Biten slot oturumundan puan kazandırır (Spec 063): mevcut kural motoru, teorik kazanç (oynanan × teorik hold) TRY karşılığı / oran, aşağı yuvarlanır.
/// Oturum kimliği kazanım anahtarıdır; aynı olay veya aynı oturum ikinci kez puan vermez (inbox + kazanım kaydı). TRY dışı için kur yoksa
/// hata fırlatır (olay yeniden denenir, gerekirse operatöre düşer).
/// </summary>
public sealed class SlotSessionEndedHandler(
    ILoyaltyAccountRepository accounts,
    ILoyaltyRuleStore rules,
    IExchangeRateQuery rates,
    ILoyaltyInbox inbox,
    ILoyaltyUnitOfWork unitOfWork) : IIntegrationEventHandler<SlotSessionEndedV1>
{
    private const string HandlerName = nameof(SlotSessionEndedHandler);

    public async Task Handle(SlotSessionEndedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        var theoreticalTry = e.TheoreticalWin;
        if (e.Currency != SupportedCurrencies.Base && e.TheoreticalWin > 0)
        {
            var rate = await rates.RateAt(e.TenantId, e.Currency, e.EndedAt, ct)
                ?? throw new InvalidOperationException($"{e.Currency} için {e.EndedAt:u} anında kur yok; slot puanı hesaplanamadı.");
            theoreticalTry = e.TheoreticalWin * rate.Buy;
        }

        var account = await accounts.Get(e.TenantId, e.PlayerId, ct);
        if (account is null)
        {
            account = LoyaltyAccount.Open(e.TenantId, e.PlayerId);
            accounts.Add(account);
        }

        // Masa rating kimlikleriyle aynı anahtar alanını paylaşmamak için ayrı, türetilmiş kaynak kimliği; yalnız ekleme: daha önce kazanılmışsa düzeltme yapılmaz.
        var sourceId = SourceIdFor(e.TenantId, e.SessionId);
        if (!account.Entries.Any(x => x.Kind == PointsEntryKind.Earned && x.SourceId == sourceId))
        {
            var rule = await rules.Current(e.TenantId, ct);
            account.EarnFromRating(sourceId, rule.PointsFor(theoreticalTry), e.Audit, e.OccurredAt, rule.EarningBasis, rule.Version);
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }

    /// <summary>SHA-256("slot-session:{tenant}:{oturum}") → Guid; masa rating kimlikleriyle çakışmaz.</summary>
    public static Guid SourceIdFor(TenantId tenantId, Guid sessionId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"slot-session:{tenantId.Value:N}:{sessionId:N}")).AsSpan(0, 16));
}
