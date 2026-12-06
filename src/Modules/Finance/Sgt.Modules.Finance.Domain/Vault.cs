using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>Ana kasa defter satırı. Hesap Vault, Drawer veya External; işaretli tutar. ShiftId yalnız Drawer satırında, TableCode yalnız Table/Drop satırında doludur.</summary>
public sealed record VaultLedgerEntry(LedgerAccount Account, Guid? ShiftId, Instrument Instrument, string Currency, decimal Amount, string? TableCode = null);

/// <summary>
/// Ana kasa (Spec 015): tesis başına tek. Stok araç/birim bazındadır ve negatif olamaz.
/// Bakiye, onaylı işlemlerin defter satırlarının türevidir; her işlemle birlikte güncellenir.
/// </summary>
public sealed class Vault
{
    private readonly Dictionary<(Instrument Instrument, string Currency), decimal> _balances = [];

    private Vault(TenantId tenantId) => TenantId = tenantId;

    public TenantId TenantId { get; }

    public IReadOnlyDictionary<(Instrument Instrument, string Currency), decimal> Balances => _balances;

    public static Vault Empty(TenantId tenantId) => new(tenantId);

    public static Vault Restore(TenantId tenantId, IEnumerable<DrawerAmount> balances)
    {
        var vault = new Vault(tenantId);
        foreach (var b in balances)
        {
            vault._balances[(b.Instrument, b.Currency)] = b.Amount;
        }

        return vault;
    }

    public decimal Balance(Instrument instrument, string currency) =>
        _balances.TryGetValue((instrument, currency), out var amount) ? amount : 0m;

    /// <summary>Ana kasa satırlarının uygulanıp uygulanamayacağı: stok eksiye düşemez.</summary>
    internal Result CanApply(IEnumerable<VaultLedgerEntry> entries) =>
        entries.Where(e => e.Account == LedgerAccount.Vault && e.Amount < 0).Any(e => Balance(e.Instrument, e.Currency) < -e.Amount)
            ? FinanceErrors.InsufficientVault
            : Result.Success();

    internal void Apply(IEnumerable<VaultLedgerEntry> entries)
    {
        foreach (var e in entries.Where(e => e.Account == LedgerAccount.Vault))
        {
            _balances[(e.Instrument, e.Currency)] = Balance(e.Instrument, e.Currency) + e.Amount;
        }
    }
}
