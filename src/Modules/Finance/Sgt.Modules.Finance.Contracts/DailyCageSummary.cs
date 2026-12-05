using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>Bir para birimindeki günlük kasa toplamları (Spec 011 KK2).</summary>
public sealed record CageCurrencyTotals(
    string Currency, decimal ChipSales, decimal ChipRedemptions, decimal ForeignBought, decimal ForeignSold, decimal ClosingVariance);

/// <summary>
/// Bir para birimindeki günlük para akışları (Spec 019 KK2); hepsi pozitif tutar, onaylı kayıtların iş günü (onay/işlem zamanı: kasa hareketiyle aynı gün) toplamıdır.
/// AccountBuyIns/AccountCashOuts: oyuncu hesabı girişi/çıkışı; AccountDiscounts: onaylı discount; MarkersIssued/MarkerRepayments: marker verilen/geri ödenen;
/// CryptoPurchases: onaylı kripto alımı (karşılık tutarı); CashCompPayouts: kasadan ödenen nakit/cashback comp.
/// </summary>
public sealed record CageFlowTotals(
    string Currency, decimal AccountBuyIns, decimal AccountCashOuts, decimal AccountDiscounts, decimal MarkersIssued, decimal MarkerRepayments,
    decimal CryptoPurchases, decimal CashCompPayouts);

/// <summary>
/// Flows eski sürümlerde yoktur (null); geriye uyumlu alan ekleme. RetryableHandResults: oyuncu hesabına işlenememiş, bekleyen (yeniden uygulanabilir)
/// el sonucu sayısı (günden bağımsız, şu an açık olanlar); sıfırdan büyükse sahibe/müdüre görünür olmalıdır.
/// </summary>
public sealed record DailyCageSummary(
    int ShiftsOpen, int ShiftsClosed, int Reversals, IReadOnlyList<CageCurrencyTotals> Currencies, IReadOnlyList<CageFlowTotals>? Flows = null,
    int RetryableHandResults = 0);

public interface IDailyCageQuery
{
    Task<DailyCageSummary> For(TenantId tenantId, BusinessDay day, CancellationToken ct);
}
