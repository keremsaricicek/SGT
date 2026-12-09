using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum MarkerStatus
{
    Pending,
    Rejected,
    Open,
    Settled,
}

public enum MarkerChangeKind
{
    Requested,
    Approved,
    Rejected,
    Repaid,
}

/// <summary>Denetime düşecek marker olayı. RepaymentAmount yalnız Repaid'de; OutstandingAfter o andaki kalan borçtur.</summary>
public sealed record MarkerChange(Guid Id, MarkerChangeKind Kind, decimal? RepaymentAmount, decimal OutstandingAfter, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>Geri ödeme kaydı (append-only). Id istemcinin idempotency anahtarıdır; OutstandingAfter ödeme anındaki kalan borçtur (tekrar istekte bu döner).</summary>
public sealed record MarkerRepayment(
    Guid Id, Guid TransactionId, Instrument Instrument, decimal Amount, decimal OutstandingAfter, Guid ShiftId, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>
/// Marker (Spec 018): oyuncuya vadeli kredi (chip). Kasiyer ister, müdür dört gözle onaylar; onayda chip çekmeceden oyuncu hesabına geçer.
/// Geri ödeme (nakit veya chip) kasiyerce anında kaydedilir; kısıtlı oyuncuda da serbesttir. Kalan borç = anapara − geri ödemeler.
/// Tahsil edilemeyen marker silme bu spec'te yoktur.
/// </summary>
public sealed class Marker
{
    public const int MaxNoteLength = 1000;

    private readonly List<MarkerRepayment> _repayments = [];
    private readonly List<MarkerRepayment> _newRepayments = [];
    private readonly List<MarkerChange> _pending = [];

    private Marker(
        Guid id, TenantId tenantId, Guid playerId, Guid shiftId, string currency, decimal amount, DateOnly dueDate, string note,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, Guid? issueTransactionId)
    {
        Id = id;
        TenantId = tenantId;
        PlayerId = playerId;
        ShiftId = shiftId;
        Currency = currency;
        Amount = amount;
        DueDate = dueDate;
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
        IssueTransactionId = issueTransactionId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    /// <summary>Marker'ı isteyen (chip'i verecek) vardiya.</summary>
    public Guid ShiftId { get; }

    public string Currency { get; }

    /// <summary>Anapara (verilen kredi).</summary>
    public decimal Amount { get; }

    public DateOnly DueDate { get; }

    /// <summary>Serbest metin (gerekçe): kişisel veya sağlık verisi yazılmaz.</summary>
    public string Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public Guid? IssueTransactionId { get; private set; }

    public IReadOnlyList<MarkerRepayment> Repayments => _repayments;

    /// <summary>Bu işlemde eklenen ve henüz yazılmamış geri ödemeler.</summary>
    public IReadOnlyList<MarkerRepayment> NewRepayments => _newRepayments;

    public IReadOnlyList<MarkerChange> PendingChanges => _pending;

    public decimal Repaid => _repayments.Sum(r => r.Amount);

    public decimal Outstanding => Decision.Status == DecisionStatus.Approved ? Amount - Repaid : 0m;

    public MarkerStatus Status => Decision.Status switch
    {
        DecisionStatus.Pending => MarkerStatus.Pending,
        DecisionStatus.Rejected => MarkerStatus.Rejected,
        _ => Outstanding == 0m ? MarkerStatus.Settled : MarkerStatus.Open,
    };

    public bool IsOverdue(DateOnly today) => Status == MarkerStatus.Open && DueDate < today;

    public static Result<Marker> Request(
        Guid id, PlayerAccount account, CashierShift shift, string currency, decimal amount, DateOnly dueDate, string? note, DateOnly today,
        MarkerPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        var c = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!SupportedCurrencies.IsSupported(c))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (!CageAmounts.IsValidPositive(amount))
        {
            return FinanceErrors.InvalidAmount;
        }

        if (policy.IsAboveCeiling(c, amount))
        {
            return FinanceErrors.AmountAboveCeiling;
        }

        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > MaxNoteLength)
        {
            return FinanceErrors.NoteRequired;
        }

        if (!policy.IsValidDueDate(today, dueDate))
        {
            return FinanceErrors.InvalidDueDate;
        }

        if (shift.TenantId != account.TenantId)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var operable = shift.CanOperate(audit);
        if (operable.IsFailure)
        {
            return operable.Error;
        }

        var drawer = shift.CanApplyCustody([new CustodyEntry(id, Instrument.Chips, c, -amount)]);
        if (drawer.IsFailure)
        {
            return drawer.Error;
        }

        var marker = new Marker(
            id, account.TenantId, account.PlayerId, shift.Id, c, amount, dueDate, note.Trim(), audit, at, FourEyesDecision.Request(audit.Actor), null, null);
        marker.Record(MarkerChangeKind.Requested, null, audit, at);
        return marker;
    }

    public static Marker Restore(
        Guid id, TenantId tenantId, Guid playerId, Guid shiftId, string currency, decimal amount, DateOnly dueDate, string note,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, Guid? issueTransactionId,
        IEnumerable<MarkerRepayment> repayments)
    {
        var marker = new Marker(id, tenantId, playerId, shiftId, currency, amount, dueDate, note, requestAudit, requestedAt, decision, decisionAudit, issueTransactionId);
        marker._repayments.AddRange(repayments);
        return marker;
    }

    /// <summary>Aynı anahtarla gelen isteğin ilk istekle aynı olup olmadığı (saklanan değerlerle).</summary>
    public bool IsSameRequest(Guid playerId, Guid shiftId, string currency, decimal amount, DateOnly dueDate, string? note) =>
        PlayerId == playerId && ShiftId == shiftId && string.Equals(Currency, currency?.Trim(), StringComparison.OrdinalIgnoreCase) && Amount == amount
        && DueDate == dueDate && string.Equals(Note, note?.Trim(), StringComparison.Ordinal);

    public static bool IsSameRepayment(MarkerRepayment existing, Instrument instrument, decimal amount, Guid shiftId) =>
        existing.Instrument == instrument && existing.Amount == amount && existing.ShiftId == shiftId;

    public MarkerRepayment? FindRepayment(Guid repaymentId) => _repayments.SingleOrDefault(r => r.Id == repaymentId);

    /// <summary>
    /// Müdür kararı. Onayda tavan, vade ve çekmece yeniden doğrulanır; onaylanırsa chip defteri döner (reddedilirse null).
    /// Oyuncu kısıtı çağıran tarafından (IPlayerStatusQuery) onaydan önce okunur.
    /// </summary>
    public Result<PlayerAccountTransaction?> Decide(
        PlayerAccount account, CashierShift? shift, bool approve, DateOnly today, MarkerPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        if (account.PlayerId != PlayerId || account.TenantId != TenantId)
        {
            return FinanceErrors.MarkerNotFound;
        }

        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        PlayerAccountTransaction? posted = null;
        if (approve)
        {
            if (policy.IsAboveCeiling(Currency, Amount))
            {
                return FinanceErrors.AmountAboveCeiling;
            }

            if (DueDate < today)
            {
                return FinanceErrors.InvalidDueDate;
            }

            if (shift is null || shift.Id != ShiftId || shift.TenantId != TenantId)
            {
                return FinanceErrors.ShiftNotFound;
            }

            var issueId = Guid.NewGuid();
            var result = account.Post(issueId, AccountTransactionKind.MarkerIssue, Instrument.Chips, Currency, Amount, shift, null, audit, at,
            [
                new(AccountHolder.Drawer, shift.Id, null, Instrument.Chips, Currency, -Amount),
                new(AccountHolder.Player, null, null, Instrument.Chips, Currency, Amount),
            ], ownerOnly: false);
            if (result.IsFailure)
            {
                return result.Error;
            }

            posted = result.Value;
            IssueTransactionId = issueId;
        }

        Decision.Decide(audit.Actor, approve, at);
        DecisionAudit = audit;
        Record(approve ? MarkerChangeKind.Approved : MarkerChangeKind.Rejected, null, audit, at);
        return posted;
    }

    /// <summary>Geri ödeme (nakit veya chip). Kasiyerin kendi açık vardiyasına yazılır; kısıtlı oyuncuda da serbesttir.</summary>
    public Result<PlayerAccountTransaction> Repay(
        Guid repaymentId, PlayerAccount account, CashierShift shift, Instrument instrument, decimal amount, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(audit);
        if (account.PlayerId != PlayerId || account.TenantId != TenantId || shift.TenantId != TenantId)
        {
            return FinanceErrors.MarkerNotFound;
        }

        if (Status != MarkerStatus.Open)
        {
            return FinanceErrors.MarkerNotOpen;
        }

        if (instrument is not (Instrument.Cash or Instrument.Chips))
        {
            return FinanceErrors.InvalidInstrument;
        }

        if (!CageAmounts.IsValidPositive(amount))
        {
            return FinanceErrors.InvalidAmount;
        }

        if (amount > Outstanding)
        {
            return FinanceErrors.RepaymentExceedsOutstanding;
        }

        var txId = Guid.NewGuid();
        List<AccountLedgerEntry> entries = instrument == Instrument.Cash
            ?
            [
                new(AccountHolder.Outside, null, null, Instrument.Cash, Currency, -amount),
                new(AccountHolder.Drawer, shift.Id, null, Instrument.Cash, Currency, amount),
            ]
            :
            [
                new(AccountHolder.Player, null, null, Instrument.Chips, Currency, -amount),
                new(AccountHolder.Drawer, shift.Id, null, Instrument.Chips, Currency, amount),
            ];
        var posted = account.Post(txId, AccountTransactionKind.MarkerRepayment, instrument, Currency, amount, shift, null, audit, at, entries);
        if (posted.IsFailure)
        {
            return posted;
        }

        var repayment = new MarkerRepayment(repaymentId, txId, instrument, amount, Outstanding - amount, shift.Id, audit, at);
        _repayments.Add(repayment);
        _newRepayments.Add(repayment);
        Record(MarkerChangeKind.Repaid, amount, audit, at);
        return posted;
    }

    public void ClearPendingChanges()
    {
        _pending.Clear();
        _newRepayments.Clear();
    }

    private void Record(MarkerChangeKind kind, decimal? repayment, AuditContext audit, DateTimeOffset at) =>
        _pending.Add(new MarkerChange(Guid.NewGuid(), kind, repayment, kind is MarkerChangeKind.Requested or MarkerChangeKind.Rejected ? 0m : Outstanding, audit, at));
}
