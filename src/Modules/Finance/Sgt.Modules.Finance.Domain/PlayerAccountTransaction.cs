using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum AccountTransactionKind
{
    BuyIn,
    PlaqueExchange,
    HandResult,
    CashOut,
    Discount,
    MarkerIssue,
    MarkerRepayment,
    CryptoPurchase,

    /// <summary>Oyuncunun masaya chip getirmesi (+) / masadan çekmesi (−) (GamingFloor Adjustment). Her zaman dört gözlü; defter: Player ↔ Outside.</summary>
    ChipAdjustment,
}

/// <summary>Defter saklayıcısı. House fiziksel değildir (casino sonucu / discount); eksiye düşebilir.</summary>
public enum AccountHolder
{
    Player,
    Drawer,
    Table,
    Outside,
    House,
}

public enum AccountChangeKind
{
    Requested,
    Approved,
    Rejected,
    /// <summary>İşlem tamamlandı ama bir eşiği aştığı için incelenmek üzere işaretlendi (ör. el sonu günlük kazanç toplamı).</summary>
    Flagged,
}

/// <summary>Oyuncu hesabı defter satırı; işaretli tutar. ShiftId yalnız Drawer, TableCode yalnız Table satırında doludur.</summary>
public sealed record AccountLedgerEntry(AccountHolder Holder, Guid? ShiftId, string? TableCode, Instrument Instrument, string Currency, decimal Amount);

/// <summary>Denetime düşecek hesap olayı.</summary>
public sealed record AccountChange(Guid Id, AccountChangeKind Kind, string Detail, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>
/// Oyuncu hesabı işlemi (Spec 017). Kimliği istemcinin verdiği idempotency anahtarıdır. Discount dışındaki türler
/// anında tamamlanır; Discount istek + ikinci kişinin kararıdır. Defter satırları yalnız tamamlanınca vardır.
/// Amount: HandResult'ta işaretli (≠ 0), diğerlerinde pozitif.
/// </summary>
public sealed class PlayerAccountTransaction
{
    private readonly List<AccountLedgerEntry> _entries = [];
    private readonly List<AccountChange> _pending = [];

    private PlayerAccountTransaction(
        Guid id, TenantId tenantId, Guid playerId, AccountTransactionKind kind, Instrument instrument, string currency, decimal amount,
        Guid? shiftId, string? tableCode, string? note, AuditContext requestAudit, DateTimeOffset requestedAt,
        bool secondApprovalRequired, FourEyesDecision decision, AuditContext? decisionAudit, decimal? discountPercent, decimal? lossBase)
    {
        Id = id;
        TenantId = tenantId;
        PlayerId = playerId;
        Kind = kind;
        Instrument = instrument;
        Currency = currency;
        Amount = amount;
        ShiftId = shiftId;
        TableCode = tableCode;
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        SecondApprovalRequired = secondApprovalRequired;
        Decision = decision;
        DecisionAudit = decisionAudit;
        DiscountPercent = discountPercent;
        LossBase = lossBase;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    public AccountTransactionKind Kind { get; }

    public Instrument Instrument { get; }

    public string Currency { get; }

    public decimal Amount { get; }

    public Guid? ShiftId { get; }

    public string? TableCode { get; }

    /// <summary>Serbest metin (discount gerekçesi): kişisel veya sağlık verisi yazılmaz.</summary>
    public string? Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public bool SecondApprovalRequired { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    /// <summary>Discount'ta istek anında kullanılan oran ve net kayıp (denetim için saklanır).</summary>
    public decimal? DiscountPercent { get; }

    public decimal? LossBase { get; }

    public IReadOnlyList<AccountLedgerEntry> Entries => _entries;

    public IReadOnlyList<AccountChange> PendingChanges => _pending;

    internal static PlayerAccountTransaction Completed(
        Guid id, TenantId tenantId, Guid playerId, AccountTransactionKind kind, Instrument instrument, string currency, decimal amount,
        Guid? shiftId, string? tableCode, IEnumerable<AccountLedgerEntry> entries, AuditContext audit, DateTimeOffset at)
    {
        var list = entries.ToList();
        if (list.GroupBy(e => (e.Instrument, e.Currency)).Any(g => g.Sum(e => e.Amount) != 0m))
        {
            throw new InvalidOperationException("Dengesiz hesap defteri üretildi; bu bir yazılım hatasıdır.");
        }

        var tx = new PlayerAccountTransaction(
            id, tenantId, playerId, kind, instrument, currency, amount, shiftId, tableCode, null, audit, at,
            false, FourEyesDecision.Restore(audit.Actor, DecisionStatus.Approved, audit.Actor, at), audit, null, null);
        tx._entries.AddRange(list);
        tx.Record(AccountChangeKind.Requested, audit, at);
        tx.Record(AccountChangeKind.Approved, audit, at);
        return tx;
    }

    internal static PlayerAccountTransaction RequestDiscount(
        Guid id, TenantId tenantId, Guid playerId, string currency, decimal amount, string note, decimal percent, decimal lossBase,
        AuditContext audit, DateTimeOffset at)
    {
        var tx = new PlayerAccountTransaction(
            id, tenantId, playerId, AccountTransactionKind.Discount, Instrument.Cash, currency, amount, null, null, note, audit, at,
            true, FourEyesDecision.Request(audit.Actor), null, percent, lossBase);
        tx.Record(AccountChangeKind.Requested, audit, at);
        return tx;
    }

    internal static PlayerAccountTransaction RequestChipAdjustment(
        Guid id, TenantId tenantId, Guid playerId, string currency, decimal delta, string tableNote, AuditContext audit, DateTimeOffset at)
    {
        var tx = new PlayerAccountTransaction(
            id, tenantId, playerId, AccountTransactionKind.ChipAdjustment, Instrument.Chips, currency, delta, null, null, tableNote, audit, at,
            true, FourEyesDecision.Request(audit.Actor), null, null, null);
        tx.Record(AccountChangeKind.Requested, audit, at);
        return tx;
    }

    public static PlayerAccountTransaction Restore(
        Guid id, TenantId tenantId, Guid playerId, AccountTransactionKind kind, Instrument instrument, string currency, decimal amount,
        Guid? shiftId, string? tableCode, string? note, AuditContext requestAudit, DateTimeOffset requestedAt, bool secondApprovalRequired,
        FourEyesDecision decision, AuditContext? decisionAudit, decimal? discountPercent, decimal? lossBase, IEnumerable<AccountLedgerEntry> entries)
    {
        var tx = new PlayerAccountTransaction(
            id, tenantId, playerId, kind, instrument, currency, amount, shiftId, tableCode, note, requestAudit, requestedAt,
            secondApprovalRequired, decision, decisionAudit, discountPercent, lossBase);
        tx._entries.AddRange(entries);
        return tx;
    }

    /// <summary>Aynı anahtarla gelen yeni isteğin ilk istekle aynı olup olmadığı (saklanan tutarlarla; yeniden hesaplama yok).</summary>
    public bool IsSameRequest(Guid playerId, AccountTransactionKind kind, Instrument instrument, string currency, decimal amount, Guid? shiftId, string? tableCode, string? note) =>
        PlayerId == playerId && Kind == kind && Instrument == instrument && string.Equals(Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase) && Amount == amount
        && ShiftId == shiftId && string.Equals(TableCode, tableCode?.Trim(), StringComparison.Ordinal)
        && string.Equals(Note, string.IsNullOrWhiteSpace(note) ? null : note.Trim(), StringComparison.Ordinal);

    /// <summary>Discount kararı. Onayda tavan, net kayıp ve hesap yeniden okunur (dört göz onayda da denetler).</summary>
    internal Result DecideDiscount(PlayerAccount account, bool approve, decimal lossBase, decimal granted, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        if (Kind != AccountTransactionKind.Discount)
        {
            return FinanceErrors.NotADiscount;
        }

        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (approve)
        {
            if (policy.IsAboveCeiling(Currency, Amount) || Amount > policy.MaxDiscount(lossBase) - granted)
            {
                return FinanceErrors.AmountAboveCeiling;
            }

            var entries = new List<AccountLedgerEntry>
            {
                new(AccountHolder.Player, null, null, Instrument.Cash, Currency, Amount),
                new(AccountHolder.House, null, null, Instrument.Cash, Currency, -Amount),
            };
            account.Apply(entries);
            _entries.AddRange(entries);
        }

        Decision.Decide(audit.Actor, approve, at);
        DecisionAudit = audit;
        Record(approve ? AccountChangeKind.Approved : AccountChangeKind.Rejected, audit, at);
        return Result.Success();
    }

    /// <summary>
    /// Chip getirme/çekme kararı (dört göz: isteyen karar veremez). Onayda tavan ve (çekmede) hesap chip'i yeniden doğrulanır; defter Player ↔ Outside'dır
    /// (masa stoğu ve kasa etkilenmez; oyuncunun kendi chip'i). Onaylı kayıt değişmez; tek seferlik karar.
    /// </summary>
    internal Result DecideChipAdjustment(PlayerAccount account, bool approve, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        if (Kind != AccountTransactionKind.ChipAdjustment)
        {
            return FinanceErrors.NotAChipAdjustment;
        }

        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (approve)
        {
            if (policy.IsAboveCeiling(Currency, Math.Abs(Amount)))
            {
                return FinanceErrors.AmountAboveCeiling;
            }

            if (Amount < 0m && account.Balance(Instrument.Chips, Currency) < -Amount)
            {
                return FinanceErrors.AccountInsufficient;
            }

            var entries = new List<AccountLedgerEntry>
            {
                new(AccountHolder.Player, null, null, Instrument.Chips, Currency, Amount),
                new(AccountHolder.Outside, null, null, Instrument.Chips, Currency, -Amount),
            };
            account.Apply(entries);
            _entries.AddRange(entries);
        }

        Decision.Decide(audit.Actor, approve, at);
        DecisionAudit = audit;
        Record(approve ? AccountChangeKind.Approved : AccountChangeKind.Rejected, audit, at);
        return Result.Success();
    }

    internal void Flag(string detail, AuditContext audit, DateTimeOffset at) =>
        _pending.Add(new AccountChange(Guid.NewGuid(), AccountChangeKind.Flagged, detail, audit, at));

    public void ClearPendingChanges() => _pending.Clear();

    private void Record(AccountChangeKind kind, AuditContext audit, DateTimeOffset at) =>
        _pending.Add(new AccountChange(Guid.NewGuid(), kind, $"{Kind} {Instrument} {Amount} {Currency}", audit, at));
}
