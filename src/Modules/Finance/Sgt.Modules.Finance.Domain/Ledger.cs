using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>Çekmecede tutulan değer türü.</summary>
public enum Instrument
{
    Cash,
    Chips,

    /// <summary>Yüksek değerli plak (plaque); değeri para birimiyle tutulur (Spec 015).</summary>
    Plaque,
}

/// <summary>Defter hesabı: çekmece veya döviz takas (FX) hesabı.</summary>
public enum LedgerAccount
{
    Drawer,
    FxClearing,

    /// <summary>Ana kasa (Spec 015). Yalnız vault_ledger_entries'te kullanılır.</summary>
    Vault,

    /// <summary>Tesis dışı saklayıcı: banka, tedarikçi (Spec 015).</summary>
    External,

    /// <summary>Nakit comp ödeme yükümlülüğünün kapanışı: çekmeceden çıkan nakdin karşı hesabı (Spec 019).</summary>
    CompPayout,

    /// <summary>F&B (restoran/bar) nakit tahsilatının karşı hesabı: çekmeceye giren nakdin kaynağı (Spec 033 KK3).</summary>
    FbSales,

    /// <summary>Personel ödemesinin (bordro net / avans) karşı hesabı: çekmeceden çıkan nakdin gideri (denetim 2026-12-05).</summary>
    StaffPayout,

    /// <summary>Otel (S Vista) nakit tahsilatı/iadesinin karşı hesabı: folio'dan gelen nakdin çekmeceye girişi/çıkışı.</summary>
    HotelSales,

    /// <summary>Turnuva nakit akışının karşı hesabı: giriş ücreti girişi, iade ve ödül çıkışı (Spec 078). Yalnız çekmece defterinde kullanılır.</summary>
    TournamentCash,

    /// <summary>Masa chip/plak stoğu (Spec 055): fill ile girer, credit ile çıkar. Yalnız vault_ledger_entries'te, masa koduyla kullanılır.</summary>
    Table,

    /// <summary>Masa drop kutusu nakdi (Spec 056): sayımla ana kasaya geçer; masa kodu taşır. Toplamın eksisi o masanın sayılmış drop'udur.</summary>
    Drop,
}

/// <summary>Bir araç ve para birimindeki tutar (açılış ve sayım için).</summary>
public sealed record DrawerAmount(Instrument Instrument, string Currency, decimal Amount);

/// <summary>Tek defter satırı. İşaretli tutar: + çekmeceye/hesaba giriş, − çıkış. Değiştirilmez.</summary>
public sealed record LedgerEntry(LedgerAccount Account, Instrument Instrument, string Currency, decimal Amount);

public enum CageTransactionType
{
    ChipSale,
    ChipRedeem,
    ExchangeForeignToBase,
    ExchangeBaseToForeign,

    /// <summary>Başka bir işlemin ters kaydı (Spec 010).</summary>
    Reversal,

    /// <summary>Kasiyerin çekmeceden ödediği nakit/cashback comp (Spec 019).</summary>
    CashCompPayout,

    /// <summary>F&B adisyonunda tahsil edilen nakdin kasiyerin çekmecesine girişi (Spec 033 KK3). Oyuncu bağı yoktur (PlayerId boş).</summary>
    FbCashReceipt,

    /// <summary>Bordro net ödemesi veya personel avansının çekmeceden nakit çıkışı. Oyuncu bağı yoktur (PlayerId boş).</summary>
    StaffPayout,

    /// <summary>Otel folio'sunda alınan nakit ödeme/depozitonun çekmeceye girişi. Oyuncu bağı yoktur (PlayerId boş).</summary>
    HotelCashReceipt,

    /// <summary>Otel folio'sunda alınmış nakit ödemenin (dört gözlü ters kayıtla) iadesinin çekmeceden çıkışı. Oyuncu bağı yoktur.</summary>
    HotelCashRefund,

    /// <summary>Turnuva giriş ücretinin çekmeceye girişi (Spec 078). Oyuncu bağı yoktur (PlayerId boş).</summary>
    TournamentEntryFee,

    /// <summary>Başlamamış turnuvadan çekilen oyuncunun giriş ücreti iadesinin çekmeceden çıkışı.</summary>
    TournamentEntryRefund,

    /// <summary>Dört göz onaylı turnuva ödülünün çekmeceden nakit çıkışı.</summary>
    TournamentPrizePayout,
}

/// <summary>
/// Kasa işlemi. Kimliği istemcinin verdiği idempotency anahtarıdır (KK5).
/// Kayıtlar para birimi bazında toplamı sıfırdır (KK7).
/// </summary>
public sealed class CageTransaction
{
    private CageTransaction(
        Guid id, CageTransactionType type, Guid playerId, Money amount, IReadOnlyList<LedgerEntry> entries, decimal? rate, AuditContext audit, DateTimeOffset occurredAt,
        Guid? reversesId = null)
    {
        ReversesId = reversesId;
        Id = id;
        Type = type;
        PlayerId = playerId;
        Amount = amount;
        Entries = entries;
        Rate = rate;
        Audit = audit;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; }

    public CageTransactionType Type { get; }

    public Guid PlayerId { get; }

    /// <summary>İstenen tutar: çip işleminde çip tutarı, döviz işleminde yabancı para tutarı.</summary>
    public Money Amount { get; }

    public IReadOnlyList<LedgerEntry> Entries { get; }

    /// <summary>Döviz işleminde kullanılan kur (1 yabancı birim = Rate TRY).</summary>
    public decimal? Rate { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset OccurredAt { get; }

    /// <summary>Ters kayıtsa, ters çevirdiği işlem.</summary>
    public Guid? ReversesId { get; }

    internal static CageTransaction Create(
        Guid id, CageTransactionType type, Guid playerId, Money amount, IReadOnlyList<LedgerEntry> entries, decimal? rate, AuditContext audit, DateTimeOffset at,
        Guid? reversesId = null)
    {
        if (entries.GroupBy(e => e.Currency).Any(g => g.Sum(e => e.Amount) != 0m))
        {
            throw new InvalidOperationException("Dengesiz defter kaydı üretildi; bu bir yazılım hatasıdır.");
        }

        return new CageTransaction(id, type, playerId, amount, entries, rate, audit, at, reversesId);
    }

    public static CageTransaction Restore(
        Guid id, CageTransactionType type, Guid playerId, Money amount, IReadOnlyList<LedgerEntry> entries, decimal? rate, AuditContext audit, DateTimeOffset at,
        Guid? reversesId) =>
        new(id, type, playerId, amount, entries, rate, audit, at, reversesId);

    /// <summary>Aynı idempotency anahtarıyla gelen isteğin ilk istekle aynı olup olmadığı (KK5).</summary>
    public bool IsSameRequest(CageTransactionType type, Guid playerId, Money amount) =>
        Type == type && PlayerId == playerId && Amount == amount;
}

/// <summary>Kapanışta bir araç/birim için beklenen, sayılan ve fark.</summary>
public sealed record ClosingCount(Instrument Instrument, string Currency, decimal Expected, decimal Counted)
{
    public decimal Variance => Counted - Expected;
}

internal static class CageAmounts
{
    public static bool IsValidPositive(decimal amount) => amount > 0 && decimal.Round(amount, 2) == amount;

    public static bool IsValidNonNegative(decimal amount) => amount >= 0 && decimal.Round(amount, 2) == amount;
}
