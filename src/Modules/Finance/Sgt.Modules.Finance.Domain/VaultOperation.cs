using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum VaultOperationKind
{
    ExternalIn,
    ExternalOut,
    DrawerIssue,
    DrawerReturn,
    Count,

    /// <summary>Masaya chip/plak doldurma: ana kasadan masaya (Spec 055).</summary>
    TableFill,

    /// <summary>Masadan chip/plak iadesi: masadan ana kasaya (Spec 055).</summary>
    TableCredit,

    /// <summary>Masa drop kutusu sayımı: sayılan nakit ana kasaya girer (Spec 056).</summary>
    TableDrop,

    /// <summary>Onaylı drop sayımının dört gözlü, tek seferlik ters kaydı (Spec 056).</summary>
    TableDropCorrection,
}

public enum VaultChangeKind
{
    Requested,
    Approved,
    Rejected,
}

/// <summary>Denetime düşecek ana kasa olayı.</summary>
public sealed record VaultChange(Guid Id, VaultChangeKind Kind, string Detail, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>Sayımda bir araç/birim için beklenen, sayılan ve fark (Spec 015 KK5).</summary>
public sealed record VaultCountResult(Instrument Instrument, string Currency, decimal Expected, decimal Counted)
{
    public decimal Variance => Counted - Expected;
}

/// <summary>
/// Ana kasa işlemi (Spec 015/016): istek + ikinci kişinin kararı. Onayda defter satırları ana kasaya ve
/// (devirde) çekmeceye birlikte yazılır. Kimliği istemcinin verdiği idempotency anahtarıdır.
/// </summary>
public sealed partial class VaultOperation
{
    private readonly List<DrawerAmount> _lines;
    private readonly List<VaultLedgerEntry> _entries = [];
    private readonly List<VaultCountResult> _countResults = [];
    private readonly List<VaultChange> _pending = [];

    private VaultOperation(
        Guid id, TenantId tenantId, VaultOperationKind kind, Guid? shiftId, IEnumerable<DrawerAmount> lines, string note,
        AuditContext requestAudit, DateTimeOffset requestedAt, bool secondApprovalRequired, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        Kind = kind;
        ShiftId = shiftId;
        _lines = lines.ToList();
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        SecondApprovalRequired = secondApprovalRequired;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public VaultOperationKind Kind { get; }

    public Guid? ShiftId { get; }

    public IReadOnlyList<DrawerAmount> Lines => _lines;

    public string Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public bool SecondApprovalRequired { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public IReadOnlyList<VaultLedgerEntry> Entries => _entries;

    public IReadOnlyList<VaultCountResult> CountResults => _countResults;

    public IReadOnlyList<VaultChange> PendingChanges => _pending;

    /// <summary>Masa işleminde (fill, credit, drop, drop düzeltmesi) masa ayrıntısı; diğer işlemlerde null.</summary>
    public TableDetails? Table { get; private set; }

    public bool IsTableOperation => Kind is VaultOperationKind.TableFill or VaultOperationKind.TableCredit or VaultOperationKind.TableDrop or VaultOperationKind.TableDropCorrection;

    public static Result<VaultOperation> Request(
        Guid id, Vault vault, CashierShift? shift, VaultOperationKind kind, IEnumerable<DrawerAmount> lines, string? note,
        VaultPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        var normalized = Normalize(kind, lines, policy);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        if (string.IsNullOrWhiteSpace(note))
        {
            return FinanceErrors.NoteRequired;
        }

        var isTransfer = kind is VaultOperationKind.DrawerIssue or VaultOperationKind.DrawerReturn;
        if (isTransfer && shift is null)
        {
            return FinanceErrors.ShiftRequired;
        }

        if (!isTransfer && shift is not null)
        {
            return FinanceErrors.ShiftNotAllowed;
        }

        var second = policy.RequiresSecondApproval(kind, normalized.Value);
        var operation = new VaultOperation(
            id, vault.TenantId, kind, shift?.Id, normalized.Value, note.Trim(), audit, at, second,
            second ? FourEyesDecision.Request(audit.Actor) : FourEyesDecision.Restore(audit.Actor, DecisionStatus.Approved, audit.Actor, at),
            second ? null : audit);

        // İstek anında da kaynak saklayıcı yetmeli (Spec 016 KK2); ikinci göz onayda yeniden okur.
        var plan = operation.Plan(vault, shift, kind, normalized.Value);
        if (plan.IsFailure)
        {
            return plan.Error;
        }

        operation.Record(VaultChangeKind.Requested, audit, at);
        if (!second)
        {
            var applied = operation.Post(vault, shift, plan.Value);
            if (applied.IsFailure)
            {
                return applied.Error;
            }

            operation.Record(VaultChangeKind.Approved, audit, at);
        }

        return operation;
    }

    public static VaultOperation Restore(
        Guid id, TenantId tenantId, VaultOperationKind kind, Guid? shiftId, IEnumerable<DrawerAmount> lines, string note, AuditContext requestAudit,
        DateTimeOffset requestedAt, bool secondApprovalRequired, FourEyesDecision decision, AuditContext? decisionAudit,
        IEnumerable<VaultLedgerEntry> entries, IEnumerable<VaultCountResult> countResults, TableDetails? table = null)
    {
        var operation = new VaultOperation(id, tenantId, kind, shiftId, lines, note, requestAudit, requestedAt, secondApprovalRequired, decision, decisionAudit)
        {
            Table = table,
        };
        operation._entries.AddRange(entries);
        operation._countResults.AddRange(countResults);
        return operation;
    }

    /// <summary>İsteğe aynı anahtarla gelen yeni isteğin aynı olup olmadığı (idempotency).</summary>
    public bool IsSameRequest(VaultOperationKind kind, Guid? shiftId, IEnumerable<DrawerAmount> lines, string? note, VaultPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var normalized = Normalize(kind, lines, policy);
        return Kind == kind && ShiftId == shiftId && normalized.IsSuccess && string.Equals(Note, note?.Trim(), StringComparison.Ordinal)
            && normalized.Value.Count == _lines.Count && normalized.Value.All(n => _lines.Contains(n));
    }

    /// <summary>Onay/red. Onayda kaynak saklayıcı, tavan ve vardiya yeniden okunur (dört göz onayda da denetler).</summary>
    public Result Decide(Vault vault, CashierShift? shift, bool approve, VaultPolicy policy, AuditContext audit, DateTimeOffset at, TableContext? table = null)
    {
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (approve)
        {
            if (CeilingApplies && _lines.Any(policy.IsAboveCeiling))
            {
                return FinanceErrors.AmountAboveCeiling;
            }

            if (Kind is VaultOperationKind.DrawerIssue or VaultOperationKind.DrawerReturn && (shift is null || shift.Id != ShiftId || shift.TenantId != TenantId))
            {
                return FinanceErrors.ShiftNotFound;
            }

            // Çekmeceden değer çıkaran iade, çekmece sahibinin (vardiya kasiyeri) bilgisi dışında yapılamaz: sahip isteyen veya onaylayan olmalıdır.
            if (Kind == VaultOperationKind.DrawerReturn && shift!.CashierId != RequestAudit.Actor && shift.CashierId != audit.Actor)
            {
                return FinanceErrors.DrawerReturnNeedsOwner;
            }

            var plan = IsTableOperation ? PlanTable(vault, table) : Plan(vault, shift, Kind, _lines);
            if (plan.IsFailure)
            {
                return plan.Error;
            }

            var posted = Post(vault, shift, plan.Value);
            if (posted.IsFailure)
            {
                return posted;
            }
        }

        Decision.Decide(audit.Actor, approve, at);
        DecisionAudit = audit;
        Record(approve ? VaultChangeKind.Approved : VaultChangeKind.Rejected, audit, at);
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();

    // Defter satırlarını ve (sayımda) sonuçları üretir; kaynak yetersizse hata döner. Durum değiştirmez.
    private Result<PostingPlan> Plan(Vault vault, CashierShift? shift, VaultOperationKind kind, IReadOnlyList<DrawerAmount> lines)
    {
        if (kind == VaultOperationKind.Count)
        {
            var keys = lines.Select(l => (l.Instrument, l.Currency)).Concat(vault.Balances.Where(b => b.Value != 0m).Select(b => b.Key)).Distinct()
                .OrderBy(k => k.Instrument).ThenBy(k => k.Currency, StringComparer.Ordinal);
            var results = keys
                .Select(k => new VaultCountResult(k.Instrument, k.Currency, vault.Balance(k.Instrument, k.Currency), lines.Where(l => l.Instrument == k.Instrument && l.Currency == k.Currency).Sum(l => l.Amount)))
                .ToList();
            return results.Any(r => r.Variance != 0m) && string.IsNullOrWhiteSpace(Note)
                ? FinanceErrors.VarianceNoteRequired
                : new PostingPlan([], results);
        }

        var entries = new List<VaultLedgerEntry>();
        foreach (var l in lines)
        {
            switch (kind)
            {
                case VaultOperationKind.ExternalIn:
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, l.Amount));
                    entries.Add(new(LedgerAccount.External, null, l.Instrument, l.Currency, -l.Amount));
                    break;
                case VaultOperationKind.ExternalOut:
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, -l.Amount));
                    entries.Add(new(LedgerAccount.External, null, l.Instrument, l.Currency, l.Amount));
                    break;
                case VaultOperationKind.DrawerIssue:
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, -l.Amount));
                    entries.Add(new(LedgerAccount.Drawer, ShiftId ?? shift?.Id, l.Instrument, l.Currency, l.Amount));
                    break;
                default:
                    entries.Add(new(LedgerAccount.Drawer, ShiftId ?? shift?.Id, l.Instrument, l.Currency, -l.Amount));
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, l.Amount));
                    break;
            }
        }

        var vaultCheck = vault.CanApply(entries);
        if (vaultCheck.IsFailure)
        {
            return vaultCheck.Error;
        }

        var drawer = DrawerEntries(entries);
        if (drawer.Count > 0)
        {
            var drawerCheck = shift!.CanApplyCustody(drawer);
            if (drawerCheck.IsFailure)
            {
                return drawerCheck.Error;
            }
        }

        return new PostingPlan(entries, []);
    }

    // Plan doğrulandıktan sonra iki tarafı birlikte uygular.
    private Result Post(Vault vault, CashierShift? shift, PostingPlan plan)
    {
        _entries.AddRange(plan.Entries);
        _countResults.AddRange(plan.CountResults);
        vault.Apply(plan.Entries);
        var drawer = DrawerEntries(plan.Entries);
        if (drawer.Count > 0)
        {
            shift!.ApplyCustody(drawer);
        }

        return Result.Success();
    }

    private List<CustodyEntry> DrawerEntries(IEnumerable<VaultLedgerEntry> entries) =>
        entries.Where(e => e.Account == LedgerAccount.Drawer).Select(e => new CustodyEntry(Id, e.Instrument, e.Currency, e.Amount)).ToList();

    private static Result<IReadOnlyList<DrawerAmount>> Normalize(VaultOperationKind kind, IEnumerable<DrawerAmount> lines, VaultPolicy policy)
    {
        var list = lines?.Select(l => l with { Currency = l.Currency?.Trim().ToUpperInvariant() ?? string.Empty }).ToList() ?? [];
        if (list.Count == 0 || list.GroupBy(l => (l.Instrument, l.Currency)).Any(g => g.Count() > 1))
        {
            return FinanceErrors.LinesRequired;
        }

        if (list.Any(l => !SupportedCurrencies.IsSupported(l.Currency)))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (list.Any(l => !CageAmounts.IsValidPositive(l.Amount)))
        {
            return FinanceErrors.InvalidAmount;
        }

        return kind != VaultOperationKind.Count && list.Any(policy.IsAboveCeiling) ? FinanceErrors.AmountAboveCeiling : Result.Success<IReadOnlyList<DrawerAmount>>(list.OrderBy(l => l.Instrument).ThenBy(l => l.Currency, StringComparer.Ordinal).ToList());
    }

    private void Record(VaultChangeKind kind, AuditContext audit, DateTimeOffset at) =>
        _pending.Add(new VaultChange(Guid.NewGuid(), kind, $"{Kind} {string.Join(", ", _lines.Select(l => $"{l.Instrument} {l.Amount} {l.Currency}"))}", audit, at));

    private sealed record PostingPlan(IReadOnlyList<VaultLedgerEntry> Entries, IReadOnlyList<VaultCountResult> CountResults);
}
