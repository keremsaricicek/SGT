using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Oyuncu hesabı onaylı hareketlerinin [from, to) (onay zamanı) aralığında oyuncu/para birimi toplamı (salt okuma, rapor kaynağı).
/// Drop tanımı (sahip onayı bekliyor): oyuncu hesabı buy-in = BuyIns (nakit) + MarkersIssued (marker). Tahsilat = MarkerRepayments.
/// </summary>
public sealed record PlayerAccountTotals(Guid PlayerId, string Currency, decimal BuyIns, decimal MarkersIssued, decimal MarkerRepayments, decimal CashOuts);

public interface IPlayerAccountReportQuery
{
    Task<IReadOnlyList<PlayerAccountTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
