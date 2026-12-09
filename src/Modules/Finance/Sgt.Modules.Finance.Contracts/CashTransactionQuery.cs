using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>Para birimi başına nakit eşik (Spec 081). Tutar ≥ MinAmount olan nakit işlemler bildirim kapsamındadır.</summary>
public sealed record CashThreshold(string Currency, decimal MinAmount);

/// <summary>Onaylı nakit oyuncu hesabı işlemi (giriş = BuyIn, çıkış = CashOut). Kişisel veri yok: yalnız oyuncu kimliği.</summary>
public sealed record CashTransactionRow(Guid TransactionId, Guid PlayerId, bool IsCashIn, string Currency, decimal Amount, DateTimeOffset At);

/// <summary>İş günü (yerel takvim), para birimi bazında onaylı nakit toplamları: CashIn (BuyIn), CashOut.</summary>
public sealed record CashDayTotals(DateOnly Day, string Currency, decimal CashIn, decimal CashOut, int Transactions);

/// <summary>Resmi rapor kaynağı (Spec 081, salt okuma): onay zamanına göre [from, to), tenant kapsamlı, filtre SQL'de.</summary>
public interface ICashTransactionQuery
{
    /// <summary>Eşiğe eşit veya üstündeki nakit işlemler (para birimi başına eşik); en eskiden, en çok take satır. Eşik listesi boşsa boş döner.</summary>
    Task<IReadOnlyList<CashTransactionRow>> AtOrAbove(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, IReadOnlyList<CashThreshold> thresholds, int take, CancellationToken ct);

    Task<IReadOnlyList<CashDayTotals>> DailyTotals(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
