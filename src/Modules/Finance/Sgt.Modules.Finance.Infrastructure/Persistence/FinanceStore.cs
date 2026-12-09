using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class TrackedShifts
{
    public Dictionary<CashierShift, ShiftRow?> Items { get; } = [];

    public Dictionary<CageAdjustmentRequest, AdjustmentRequestRow?> Adjustments { get; } = [];

    public Dictionary<TenantId, (Vault Vault, List<VaultBalanceRow> Rows)> Vaults { get; } = [];

    public Dictionary<VaultOperation, VaultOperationRow?> Operations { get; } = [];

    public Dictionary<(TenantId Tenant, Guid Player), (PlayerAccount Account, List<PlayerAccountBalanceRow> Rows)> Accounts { get; } = [];

    public Dictionary<PlayerAccountTransaction, PlayerAccountTransactionRow?> AccountTransactions { get; } = [];

    public Dictionary<Marker, MarkerRow?> Markers { get; } = [];

    public Dictionary<CryptoPurchase, CryptoPurchaseRow?> CryptoPurchases { get; } = [];

    public Dictionary<CashCompPayout, CashCompPayoutRow?> Payouts { get; } = [];

    public Dictionary<FacilitySettingProposal, FacilitySettingProposalRow?> SettingProposals { get; } = [];
}

internal static class FinanceMapping
{
    public static CashierShift ToDomain(ShiftRow row, IEnumerable<CustodyEntry> custody) =>
        CashierShift.Restore(
            row.Id, new TenantId(row.TenantId), new UserId(row.CashierId), row.Terminal, row.OpenedAt, row.ClosedAt, row.ClosingNote,
            row.Opening.Select(o => new DrawerAmount(Enum.Parse<Instrument>(o.Instrument), o.Currency, o.Amount)),
            row.Transactions.OrderBy(t => t.OccurredAt).Select(ToDomain),
            row.ClosingCounts.Select(c => new ClosingCount(Enum.Parse<Instrument>(c.Instrument), c.Currency, c.Expected, c.Counted)),
            custody);

    public static CageTransaction ToDomain(CageTransactionRow t) =>
        CageTransaction.Restore(
            t.Id, Enum.Parse<CageTransactionType>(t.Type), t.PlayerId, Money.Of(t.Amount, t.Currency),
            t.Entries.Select(e => new LedgerEntry(Enum.Parse<LedgerAccount>(e.Account), Enum.Parse<Instrument>(e.Instrument), e.Currency, e.Amount)).ToList(),
            t.Rate,
            new AuditContext(new UserId(t.ActorId), t.Terminal, ReasonCode.Of(t.ReasonCode), t.CorrelationId),
            t.OccurredAt,
            t.ReversesId);

    /// <summary>Domain'deki yeni satırları ekler; mevcut değer satırlarına dokunmaz (append-only).</summary>
    public static void CopyTo(CashierShift shift, ShiftRow row)
    {
        row.Id = shift.Id;
        row.TenantId = shift.TenantId.Value;
        row.CashierId = shift.CashierId.Value;
        row.Terminal = shift.Terminal;
        row.OpenedAt = shift.OpenedAt;
        row.ClosedAt = shift.ClosedAt;
        row.ClosingNote = shift.ClosingNote;
        row.TransactionCount = shift.ChangeCount;

        if (row.Opening.Count == 0)
        {
            row.Opening.AddRange(shift.Opening.Select(o => new OpeningAmountRow
            {
                ShiftId = shift.Id, Instrument = o.Instrument.ToString(), Currency = o.Currency, Amount = o.Amount,
            }));
        }

        var persisted = row.Transactions.Select(t => t.Id).ToHashSet();
        foreach (var t in shift.Transactions.Where(t => !persisted.Contains(t.Id)))
        {
            row.Transactions.Add(new CageTransactionRow
            {
                Id = t.Id, TenantId = shift.TenantId.Value, ShiftId = shift.Id, Type = t.Type.ToString(), PlayerId = t.PlayerId,
                Amount = t.Amount.Amount, Currency = t.Amount.Currency, Rate = t.Rate,
                ActorId = t.Audit.Actor.Value, Terminal = t.Audit.Terminal, ReasonCode = t.Audit.Reason.Value, CorrelationId = t.Audit.CorrelationId,
                OccurredAt = t.OccurredAt,
                ReversesId = t.ReversesId,
                Entries = t.Entries.Select(e => new LedgerEntryRow
                {
                    Id = Guid.NewGuid(), TransactionId = t.Id, Account = e.Account.ToString(), Instrument = e.Instrument.ToString(),
                    Currency = e.Currency, Amount = e.Amount,
                }).ToList(),
            });
        }

        if (row.ClosingCounts.Count == 0)
        {
            row.ClosingCounts.AddRange(shift.ClosingCounts.Select(c => new ClosingCountRow
            {
                ShiftId = shift.Id, Instrument = c.Instrument.ToString(), Currency = c.Currency, Expected = c.Expected, Counted = c.Counted,
            }));
        }
    }

    public static CageShiftChangedV1 ToEvent(CashierShift shift, ShiftChange change) => new(
        change.Id, change.Audit.CorrelationId, change.OccurredAt, shift.TenantId, change.Audit, shift.Id, change.TransactionId,
        change.Kind.ToString(), change.Detail);
}

internal sealed class ShiftRepository(FinanceDbContext db, TrackedShifts tracked) : IShiftRepository
{
    public async Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct)
    {
        var row = await db.Shifts
            .Include(s => s.Opening)
            .Include(s => s.Transactions).ThenInclude(t => t.Entries)
            .Include(s => s.ClosingCounts)
            .AsSplitQuery()
            .SingleOrDefaultAsync(s => s.TenantId == tenantId.Value && s.Id == shiftId, ct);
        if (row is null)
        {
            return null;
        }

        var custody = await db.Set<VaultLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.ShiftId == shiftId && e.Account == nameof(LedgerAccount.Drawer))
            .OrderBy(e => e.Id)
            .Select(e => new CustodyEntry(e.OperationId, Enum.Parse<Instrument>(e.Instrument), e.Currency, e.Amount))
            .ToListAsync(ct);

        // Oyuncu hesabı işlemlerinin (buy-in, cash-out) çekmeceye yansıyan satırları (Spec 017).
        custody.AddRange(await db.Set<PlayerLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.ShiftId == shiftId && e.Holder == nameof(AccountHolder.Drawer))
            .OrderBy(e => e.Id)
            .Select(e => new CustodyEntry(e.TransactionId, Enum.Parse<Instrument>(e.Instrument), e.Currency, e.Amount))
            .ToListAsync(ct));
        var shift = FinanceMapping.ToDomain(row, custody);
        tracked.Items[shift] = row;
        return shift;
    }

    public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) =>
        db.Shifts.AnyAsync(s => s.TenantId == tenantId.Value && s.ClosedAt == null && (s.CashierId == cashier.Value || s.Terminal == terminal), ct);

    public async Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct)
    {
        var row = await db.Transactions.AsNoTracking().Include(t => t.Entries)
            .SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Id == transactionId, ct);
        return row is null ? null : new TransactionLookup(row.ShiftId, FinanceMapping.ToDomain(row));
    }

    public async Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct) =>
        await db.Shifts.Where(s => s.TenantId == tenantId.Value && s.CashierId == cashier.Value && s.ClosedAt == null)
            .Select(s => (Guid?)s.Id).SingleOrDefaultAsync(ct);

    public void Add(CashierShift shift) => tracked.Items[shift] = null;
}

internal sealed class ShiftListQuery(FinanceDbContext db) : IShiftListQuery
{
    public async Task<IReadOnlyList<ShiftListItem>> List(TenantId tenantId, bool? open, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.Shifts.AsNoTracking().Where(s => s.TenantId == tenantId.Value);
        if (open is { } isOpen)
        {
            query = isOpen ? query.Where(s => s.ClosedAt == null) : query.Where(s => s.ClosedAt != null);
        }

        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(s => s.OpenedAt < at || (s.OpenedAt == at && s.Id.CompareTo(id) < 0));
        }

        return await query.OrderByDescending(s => s.OpenedAt).ThenByDescending(s => s.Id).Take(take)
            .Select(s => new ShiftListItem(s.Id, s.CashierId, s.Terminal, s.OpenedAt, s.ClosedAt)).ToListAsync(ct);
    }
}

internal sealed class CageAdjustmentRepository(FinanceDbContext db, TrackedShifts tracked) : ICageAdjustmentRepository
{
    public async Task<CageAdjustmentRequest?> Get(TenantId tenantId, Guid requestId, CancellationToken ct)
    {
        var row = await db.AdjustmentRequests.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == requestId, ct);
        if (row is null)
        {
            return null;
        }

        var request = CageAdjustmentRequest.Restore(
            row.Id, tenantId, row.ShiftId, row.TransactionId, row.Note, row.RequestedAt,
            FourEyesDecision.Restore(new UserId(row.RequestedBy), Enum.Parse<DecisionStatus>(row.Status), row.DecidedBy is { } by ? new UserId(by) : null, row.DecidedAt),
            row.ReversalId);
        tracked.Adjustments[request] = row;
        return request;
    }

    public void Add(CageAdjustmentRequest request) => tracked.Adjustments[request] = null;
}

internal sealed class VaultRepository(FinanceDbContext db, TrackedShifts tracked) : IVaultRepository
{
    public async Task<Vault> GetVault(TenantId tenantId, CancellationToken ct)
    {
        if (tracked.Vaults.TryGetValue(tenantId, out var known))
        {
            return known.Vault;
        }

        var rows = await db.VaultBalances.Where(b => b.TenantId == tenantId.Value).ToListAsync(ct);
        var vault = Vault.Restore(tenantId, rows.Select(b => new DrawerAmount(Enum.Parse<Instrument>(b.Instrument), b.Currency, b.Amount)));
        tracked.Vaults[tenantId] = (vault, rows);
        return vault;
    }

    public async Task<VaultOperation?> GetOperation(TenantId tenantId, Guid operationId, CancellationToken ct)
    {
        var row = await db.VaultOperations
            .Include(o => o.Lines).Include(o => o.Entries).Include(o => o.CountResults)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.TenantId == tenantId.Value && o.Id == operationId, ct);
        if (row is null)
        {
            return null;
        }

        var operation = VaultMapping.ToDomain(row);
        tracked.Operations[operation] = row;
        return operation;
    }

    public void Add(VaultOperation operation) => tracked.Operations[operation] = null;
}

internal static class VaultMapping
{
    public static VaultOperation ToDomain(VaultOperationRow r) =>
        VaultOperation.Restore(
            r.Id, new TenantId(r.TenantId), Enum.Parse<VaultOperationKind>(r.Kind), r.ShiftId,
            r.Lines.Select(l => new DrawerAmount(Enum.Parse<Instrument>(l.Instrument), l.Currency, l.Amount)),
            r.Note,
            new AuditContext(new UserId(r.RequestedBy), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId),
            r.RequestedAt,
            r.SecondApprovalRequired,
            FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
            r.DecidedBy is { } who && r.DecisionTerminal is { } terminal && r.DecisionReasonCode is { } reason && r.DecisionCorrelationId is { } correlation
                ? new AuditContext(new UserId(who), terminal, ReasonCode.Of(reason), correlation)
                : null,
            r.Entries.Select(e => new VaultLedgerEntry(Enum.Parse<LedgerAccount>(e.Account), e.ShiftId, Enum.Parse<Instrument>(e.Instrument), e.Currency, e.Amount, e.TableCode)),
            r.CountResults.Select(c => new VaultCountResult(Enum.Parse<Instrument>(c.Instrument), c.Currency, c.Expected, c.Counted)),
            r.TableCode is null
                ? null
                : new TableDetails(
                    r.TableCode, r.DropSessionId, r.ReversesId, r.VarianceFlagged,
                    r.Lines.Where(l => l.Expected is not null).Select(l => new DrawerAmount(Enum.Parse<Instrument>(l.Instrument), l.Currency, l.Expected!.Value)).ToList()));

    /// <summary>Başlığı yazar; satırlar yalnız ilk yazımda, defter ve sayım sonuçları onayda bir kez eklenir (append-only).</summary>
    public static void CopyTo(VaultOperation op, VaultOperationRow row)
    {
        row.Id = op.Id;
        row.TenantId = op.TenantId.Value;
        row.Kind = op.Kind.ToString();
        row.ShiftId = op.ShiftId;
        row.TableCode = op.Table?.TableCode;
        row.DropSessionId = op.Table?.DropSessionId;
        row.ReversesId = op.Table?.ReversesId;
        row.VarianceFlagged = op.Table?.VarianceFlagged ?? false;
        row.Note = op.Note;
        row.RequestedAt = op.RequestedAt;
        row.RequestedBy = op.RequestAudit.Actor.Value;
        row.Terminal = op.RequestAudit.Terminal;
        row.ReasonCode = op.RequestAudit.Reason.Value;
        row.CorrelationId = op.RequestAudit.CorrelationId;
        row.SecondApprovalRequired = op.SecondApprovalRequired;
        row.Status = op.Decision.Status.ToString();
        row.DecidedBy = op.Decision.DecidedBy?.Value;
        row.DecidedAt = op.Decision.DecidedAt;
        row.DecisionTerminal = op.DecisionAudit?.Terminal;
        row.DecisionReasonCode = op.DecisionAudit?.Reason.Value;
        row.DecisionCorrelationId = op.DecisionAudit?.CorrelationId;

        if (row.Lines.Count == 0)
        {
            row.Lines.AddRange(op.Lines.Select(l => new VaultOperationLineRow
            {
                TenantId = op.TenantId.Value, OperationId = op.Id, Instrument = l.Instrument.ToString(), Currency = l.Currency, Amount = l.Amount,
                Expected = op.Table?.Expected.Where(e => e.Instrument == l.Instrument && e.Currency == l.Currency).Select(e => (decimal?)e.Amount).SingleOrDefault(),
            }));
        }

        if (row.Entries.Count == 0)
        {
            row.Entries.AddRange(op.Entries.Select(e => new VaultLedgerEntryRow
            {
                Id = Guid.NewGuid(), TenantId = op.TenantId.Value, OperationId = op.Id, Account = e.Account.ToString(), ShiftId = e.ShiftId,
                Instrument = e.Instrument.ToString(), Currency = e.Currency, Amount = e.Amount, TableCode = e.TableCode,
            }));
        }

        if (row.CountResults.Count == 0)
        {
            row.CountResults.AddRange(op.CountResults.Select(c => new VaultCountResultRow
            {
                TenantId = op.TenantId.Value, OperationId = op.Id, Instrument = c.Instrument.ToString(), Currency = c.Currency, Expected = c.Expected, Counted = c.Counted,
            }));
        }
    }

    public static VaultOperationChangedV1 ToEvent(VaultOperation op, VaultChange change) => new(
        change.Id, change.Audit.CorrelationId, change.OccurredAt, op.TenantId, change.Audit, op.Id, op.Kind.ToString(), change.Kind.ToString(),
        op.ShiftId, op.SecondApprovalRequired, op.Lines.Select(l => new VaultLineDto(l.Instrument.ToString(), l.Currency, l.Amount)).ToList(),
        op.Table?.TableCode, op.Table?.DropSessionId, op.Table?.VarianceFlagged ?? false);
}

internal sealed class VaultQuery(FinanceDbContext db) : IVaultQuery
{
    public async Task<IReadOnlyList<DrawerAmount>> Stock(TenantId tenantId, CancellationToken ct)
    {
        var rows = await db.VaultBalances.AsNoTracking()
            .Where(b => b.TenantId == tenantId.Value && b.Amount != 0)
            .OrderBy(b => b.Instrument).ThenBy(b => b.Currency)
            .ToListAsync(ct);
        return rows.Select(b => new DrawerAmount(Enum.Parse<Instrument>(b.Instrument), b.Currency, b.Amount)).ToList();
    }

    public async Task<IReadOnlyList<VaultConsistencyLine>> Consistency(TenantId tenantId, CancellationToken ct)
    {
        await using var consistent = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var balances = await db.VaultBalances.AsNoTracking()
            .Where(b => b.TenantId == tenantId.Value)
            .Select(b => new { b.Instrument, b.Currency, b.Amount })
            .ToListAsync(ct);
        var ledger = await db.Set<VaultLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.Account == nameof(LedgerAccount.Vault))
            .GroupBy(e => new { e.Instrument, e.Currency })
            .Select(g => new { g.Key.Instrument, g.Key.Currency, Total = g.Sum(e => e.Amount) })
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);

        return balances.Select(b => (b.Instrument, b.Currency))
            .Union(ledger.Select(l => (l.Instrument, l.Currency)))
            .OrderBy(k => k.Instrument, StringComparer.Ordinal).ThenBy(k => k.Currency, StringComparer.Ordinal)
            .Select(k => new VaultConsistencyLine(
                k.Instrument, k.Currency,
                balances.Where(b => b.Instrument == k.Instrument && b.Currency == k.Currency).Sum(b => b.Amount),
                ledger.Where(l => l.Instrument == k.Instrument && l.Currency == k.Currency).Sum(l => l.Total)))
            .ToList();
    }

    public async Task<IReadOnlyList<VaultOperationView>> List(TenantId tenantId, VaultOperationFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.VaultOperations.AsNoTracking().Where(o => o.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(o => o.Status == name);
        }

        if (filter.Kind is { } kind)
        {
            var name = kind.ToString();
            query = query.Where(o => o.Kind == name);
        }

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(o => o.RequestedAt < at || (o.RequestedAt == at && o.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query
            .OrderByDescending(o => o.RequestedAt).ThenByDescending(o => o.Id)
            .Take(filter.Take)
            .Include(o => o.Lines).Include(o => o.CountResults)
            .AsSplitQuery()
            .ToListAsync(ct);

        return rows.Select(o => new VaultOperationView(
            o.Id, o.Kind, o.Status, o.ShiftId,
            o.Lines.OrderBy(l => l.Instrument).ThenBy(l => l.Currency).Select(l => new VaultLineView(l.Instrument, l.Currency, l.Amount)).ToList(),
            o.Note, o.RequestedAt, o.RequestedBy, o.DecidedBy, o.DecidedAt, o.SecondApprovalRequired,
            o.CountResults.OrderBy(c => c.Instrument).ThenBy(c => c.Currency).Select(c => new VaultCountView(c.Instrument, c.Currency, c.Expected, c.Counted, c.Counted - c.Expected)).ToList())).ToList();
    }
}

internal sealed class FinanceUnitOfWork(FinanceDbContext db, TrackedShifts tracked, IntegrationEventSerializer serializer) : IFinanceUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        foreach (var (shift, existing) in tracked.Items.ToList())
        {
            var row = existing ?? new ShiftRow();
            if (existing is null)
            {
                db.Shifts.Add(row);
                tracked.Items[shift] = row;
            }

            FinanceMapping.CopyTo(shift, row);
            foreach (var change in shift.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(FinanceMapping.ToEvent(shift, change)));
            }
        }

        foreach (var (request, existing) in tracked.Adjustments.ToList())
        {
            var row = existing ?? db.AdjustmentRequests.Add(new AdjustmentRequestRow()).Entity;
            tracked.Adjustments[request] = row;
            row.Id = request.Id;
            row.TenantId = request.TenantId.Value;
            row.ShiftId = request.ShiftId;
            row.TransactionId = request.TransactionId;
            row.Note = request.Note;
            row.RequestedAt = request.RequestedAt;
            row.RequestedBy = request.Decision.RequestedBy.Value;
            row.Status = request.Decision.Status.ToString();
            row.DecidedBy = request.Decision.DecidedBy?.Value;
            row.DecidedAt = request.Decision.DecidedAt;
            row.ReversalId = request.ReversalId;
            foreach (var change in request.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(new CageShiftChangedV1(
                    change.Id, change.Audit.CorrelationId, change.OccurredAt, request.TenantId, change.Audit, request.ShiftId, change.TransactionId,
                    change.Kind.ToString(), change.Detail)));
            }

            request.ClearPendingChanges();
        }

        // Sayım onayı bakiyeyi değiştirmez ama "beklenen" bakiyeyi okur: kasa satırları dokunulur (xmin), eşzamanlı hareket varsa çakışma → 409, bayat fark yazılmaz.
        var touchVault = tracked.Operations.Keys.Any(o => o.Kind == VaultOperationKind.Count && o.PendingChanges.Any(c => c.Kind == VaultChangeKind.Approved));
        foreach (var (operation, existing) in tracked.Operations.ToList())
        {
            var row = existing ?? db.VaultOperations.Add(new VaultOperationRow()).Entity;
            tracked.Operations[operation] = row;
            VaultMapping.CopyTo(operation, row);
            foreach (var change in operation.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(VaultMapping.ToEvent(operation, change)));
            }

            operation.ClearPendingChanges();
        }

        foreach (var (transaction, existing) in tracked.AccountTransactions.ToList())
        {
            var row = existing ?? db.PlayerTransactions.Add(new PlayerAccountTransactionRow()).Entity;
            tracked.AccountTransactions[transaction] = row;
            PlayerAccountMapping.CopyTo(transaction, row);
            foreach (var change in transaction.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(PlayerAccountMapping.ToEvent(transaction, change)));
            }

            transaction.ClearPendingChanges();
        }

        foreach (var (marker, existing) in tracked.Markers.ToList())
        {
            var row = existing ?? db.Markers.Add(new MarkerRow()).Entity;
            tracked.Markers[marker] = row;
            MarkerMapping.CopyTo(marker, row);
            foreach (var change in marker.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(MarkerMapping.ToEvent(marker, change)));
            }

            marker.ClearPendingChanges();
        }

        foreach (var (purchase, existing) in tracked.CryptoPurchases.ToList())
        {
            var row = existing ?? db.CryptoPurchases.Add(new CryptoPurchaseRow()).Entity;
            tracked.CryptoPurchases[purchase] = row;
            CryptoMapping.CopyTo(purchase, row);
            foreach (var change in purchase.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(CryptoMapping.ToEvent(purchase, change)));
            }

            purchase.ClearPendingChanges();
        }

        foreach (var (payout, existing) in tracked.Payouts.ToList())
        {
            var row = existing ?? db.CashCompPayouts.Add(new CashCompPayoutRow()).Entity;
            tracked.Payouts[payout] = row;
            CashCompMapping.CopyTo(payout, row);
            foreach (var change in payout.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(CashCompMapping.ToEvent(payout, change)));
            }

            payout.ClearPendingChanges();
        }

        foreach (var (proposal, existing) in tracked.SettingProposals.ToList())
        {
            var row = existing ?? db.SettingProposals.Add(new FacilitySettingProposalRow()).Entity;
            tracked.SettingProposals[proposal] = row;
            SettingsMapping.CopyTo(proposal, row);
            foreach (var change in proposal.PendingChanges)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(SettingsMapping.ToEvent(proposal, change)));
                if (change.Kind == SettingChangeKind.Approved)
                {
                    db.SettingVersions.Add(SettingsMapping.ToVersion(proposal, change));
                }
            }

            proposal.ClearPendingChanges();
        }

        foreach (var (account, rows) in tracked.Accounts.Values)
        {
            foreach (var ((instrument, currency), amount) in account.Balances)
            {
                var row = rows.SingleOrDefault(r => r.Instrument == instrument.ToString() && r.Currency == currency);
                if (row is null)
                {
                    rows.Add(db.PlayerBalances.Add(new PlayerAccountBalanceRow
                    {
                        TenantId = account.TenantId.Value, PlayerId = account.PlayerId, Instrument = instrument.ToString(), Currency = currency, Amount = amount,
                    }).Entity);
                }
                else
                {
                    row.Amount = amount;
                }
            }
        }

        foreach (var (vault, rows) in tracked.Vaults.Values)
        {
            foreach (var ((instrument, currency), amount) in vault.Balances)
            {
                var row = rows.SingleOrDefault(r => r.Instrument == instrument.ToString() && r.Currency == currency);
                if (row is null)
                {
                    rows.Add(db.VaultBalances.Add(new VaultBalanceRow { TenantId = vault.TenantId.Value, Instrument = instrument.ToString(), Currency = currency, Amount = amount }).Entity);
                }
                else
                {
                    row.Amount = amount;
                }
            }

            if (touchVault)
            {
                foreach (var row in rows.Where(r => db.Entry(r).State != EntityState.Added))
                {
                    db.Entry(row).State = EntityState.Modified;
                }
            }
        }

        var dbTransaction = db.Database.CurrentTransaction; // yalnız satır kilidi alan komutlar açar (ör. StaffPayout uygulama)
        try
        {
            await db.SaveChangesAsync(ct);
            if (dbTransaction is not null)
            {
                await dbTransaction.CommitAsync(ct);
            }
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Vardiya aynı anda başka bir işlemle değişti; tekrar deneyin.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "SG002" })
        {
            // Masa defter stoğu (credit): eşzamanlı işlem stoğu tükettiyse, yeniden okunup tekrar denenir.
            throw new ConcurrencyConflictException("Masa defter stoğu aynı anda değişti; tekrar deneyin.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "SG001" })
        {
            // Masa stoğu kuralı (el sonu kazancı): eşzamanlı işlem masa stoğunu tükettiyse, yeniden okunup tekrar denenir.
            throw new ConcurrencyConflictException("Masa stoğu aynı anda değişti; tekrar deneyin.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı işlem anahtarı veya açık vardiya aynı anda kaydedildi.", e);
        }

        foreach (var shift in tracked.Items.Keys)
        {
            shift.ClearPendingChanges();
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<FinanceDbContext>
{
    public FinanceDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FinanceDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", FinanceDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
