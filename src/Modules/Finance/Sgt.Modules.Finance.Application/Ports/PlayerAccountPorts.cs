using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

/// <summary>Oyuncu hesabı (Spec 017): hesap her zaman vardır (yoksa boş döner). Kayıtlar izlenir, commit'te yazılır.</summary>
public interface IPlayerAccountRepository
{
    Task<PlayerAccount> GetAccount(TenantId tenantId, Guid playerId, CancellationToken ct);

    Task<PlayerAccountTransaction?> GetTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct);

    void Add(PlayerAccountTransaction transaction);
}

/// <summary>Oyuncu hesabı tesis politikası (tavan, discount oranı); varsayılanı güvenlidir.</summary>
public interface IPlayerAccountPolicyProvider
{
    Task<PlayerAccountPolicy> Get(TenantId tenantId, CancellationToken ct);
}

/// <summary>NetFlow: buy-in − cash-out (chip/plak). Discounted: onaylı ve bekleyen discount toplamı.</summary>
public sealed record AccountFlow(decimal NetFlow, decimal Discounted);

public sealed record AccountBalanceView(string Instrument, string Currency, decimal Amount);

public sealed record AccountMovementView(string Holder, string Instrument, string Currency, decimal Amount);

public sealed record AccountTransactionView(
    Guid Id,
    Guid PlayerId,
    string Kind,
    string Status,
    string Instrument,
    string Currency,
    decimal Amount,
    Guid? ShiftId,
    string? TableCode,
    string? Note,
    DateTimeOffset RequestedAt,
    Guid RequestedBy,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    bool SecondApprovalRequired,
    decimal? DiscountPercent,
    decimal? LossBase);

public sealed record AccountTransactionFilter(AccountTransactionKind? Kind, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

/// <summary>Bir araç/para birimi için saklayıcı toplamları (aralıkta). Difference = tüm saklayıcıların toplamı; 0 olmalıdır.</summary>
public sealed record ReconciliationLine(string Instrument, string Currency, decimal Player, decimal Drawer, decimal Table, decimal Outside, decimal House)
{
    public decimal Difference => Player + Drawer + Table + Outside + House;
}

/// <summary>
/// UnappliedHands: oyuncu hesabına işlenememiş, bekleyen (Retryable) el sonuçları (günden bağımsız, şu an açık olanlar); Floor ↔ Finance farkıdır
/// ve varsa Balanced false olur.
/// </summary>
public sealed record AccountReconciliation(
    DateTimeOffset From, DateTimeOffset To, IReadOnlyList<ReconciliationLine> Lines, IReadOnlyList<AccountBalanceView> PlayerBalances, bool Balanced,
    IReadOnlyList<UnappliedHandLine>? UnappliedHands = null);

/// <summary>Oyuncu hesabı okuma modeli: filtre ve sayfalama SQL'de, mutabakat tutarlı (RepeatableRead) okumada yapılır.</summary>
public interface IPlayerAccountQuery
{
    Task<IReadOnlyList<DrawerAmount>> Balances(TenantId tenantId, Guid playerId, CancellationToken ct);

    Task<IReadOnlyList<AccountTransactionView>> List(TenantId tenantId, Guid playerId, AccountTransactionFilter filter, CancellationToken ct);

    /// <summary>
    /// Aralıkta akış: buy-in − cash-out (chip/plak) ve verilmiş/bekleyen discount toplamı (<paramref name="excludeId"/> hariç).
    /// Discount tavanı için kullanılır; yalnız verilen aralığı okur.
    /// </summary>
    Task<AccountFlow> Flow(TenantId tenantId, Guid playerId, string currency, DateTimeOffset from, DateTimeOffset to, Guid? excludeId, CancellationToken ct);

    /// <summary>
    /// Mutabakat: [from, to) aralığında saklayıcı toplamları (her hareket dengeli olmalı) ve oyuncu bakiye satırlarının TÜM ZAMANLAR defter toplamıyla
    /// eşitliği (bakiye tüm geçmişin türevidir; yalnız pencereyle karşılaştırmak yanlış fark üretir). Balanced ikisini de içerir.
    /// </summary>
    Task<AccountReconciliation> Reconcile(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    /// <summary>Masanın para birimindeki chip stoğu: masa saklayıcısı defter satırlarının toplamı (masa eksiye düşemez kuralı için).</summary>
    Task<decimal> TableChips(TenantId tenantId, string tableCode, string currency, CancellationToken ct);

    /// <summary>Kullanıcının aralıkta girdiği el sonu kazançlarının toplamı (günlük işaretleme eşiği için).</summary>
    Task<decimal> HandWinsBy(TenantId tenantId, UserId actor, string currency, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
