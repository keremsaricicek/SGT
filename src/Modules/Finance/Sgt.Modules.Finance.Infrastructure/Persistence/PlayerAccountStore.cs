using System.Data;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class PlayerAccountRepository(FinanceDbContext db, TrackedShifts tracked) : IPlayerAccountRepository
{
    public async Task<PlayerAccount> GetAccount(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        if (tracked.Accounts.TryGetValue((tenantId, playerId), out var known))
        {
            return known.Account;
        }

        var rows = await db.PlayerBalances.Where(b => b.TenantId == tenantId.Value && b.PlayerId == playerId).ToListAsync(ct);
        var account = PlayerAccount.Restore(tenantId, playerId, rows.Select(b => new DrawerAmount(Enum.Parse<Instrument>(b.Instrument), b.Currency, b.Amount)));
        tracked.Accounts[(tenantId, playerId)] = (account, rows);
        return account;
    }

    public async Task<PlayerAccountTransaction?> GetTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct)
    {
        var row = await db.PlayerTransactions.Include(t => t.Entries)
            .SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Id == transactionId, ct);
        if (row is null)
        {
            return null;
        }

        var transaction = PlayerAccountMapping.ToDomain(row);
        tracked.AccountTransactions[transaction] = row;
        return transaction;
    }

    public void Add(PlayerAccountTransaction transaction) => tracked.AccountTransactions[transaction] = null;
}

internal static class PlayerAccountMapping
{
    public static PlayerAccountTransaction ToDomain(PlayerAccountTransactionRow r) =>
        PlayerAccountTransaction.Restore(
            r.Id, new TenantId(r.TenantId), r.PlayerId, Enum.Parse<AccountTransactionKind>(r.Kind), Enum.Parse<Instrument>(r.Instrument), r.Currency, r.Amount,
            r.ShiftId, r.TableCode, r.Note,
            new AuditContext(new UserId(r.RequestedBy), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId),
            r.RequestedAt, r.SecondApprovalRequired,
            FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
            r.DecidedBy is { } who && r.DecisionTerminal is { } terminal && r.DecisionReasonCode is { } reason && r.DecisionCorrelationId is { } correlation
                ? new AuditContext(new UserId(who), terminal, ReasonCode.Of(reason), correlation)
                : null,
            r.DiscountPercent, r.LossBase,
            r.Entries.Select(e => new AccountLedgerEntry(Enum.Parse<AccountHolder>(e.Holder), e.ShiftId, e.TableCode, Enum.Parse<Instrument>(e.Instrument), e.Currency, e.Amount)));

    /// <summary>Başlığı yazar; defter satırları karar anında bir kez eklenir (append-only).</summary>
    public static void CopyTo(PlayerAccountTransaction tx, PlayerAccountTransactionRow row)
    {
        row.Id = tx.Id;
        row.TenantId = tx.TenantId.Value;
        row.PlayerId = tx.PlayerId;
        row.Kind = tx.Kind.ToString();
        row.Instrument = tx.Instrument.ToString();
        row.Currency = tx.Currency;
        row.Amount = tx.Amount;
        row.ShiftId = tx.ShiftId;
        row.TableCode = tx.TableCode;
        row.Note = tx.Note;
        row.RequestedAt = tx.RequestedAt;
        row.RequestedBy = tx.RequestAudit.Actor.Value;
        row.Terminal = tx.RequestAudit.Terminal;
        row.ReasonCode = tx.RequestAudit.Reason.Value;
        row.CorrelationId = tx.RequestAudit.CorrelationId;
        row.SecondApprovalRequired = tx.SecondApprovalRequired;
        row.Status = tx.Decision.Status.ToString();
        row.DecidedBy = tx.Decision.DecidedBy?.Value;
        row.DecidedAt = tx.Decision.DecidedAt;
        row.DecisionTerminal = tx.DecisionAudit?.Terminal;
        row.DecisionReasonCode = tx.DecisionAudit?.Reason.Value;
        row.DecisionCorrelationId = tx.DecisionAudit?.CorrelationId;
        row.DiscountPercent = tx.DiscountPercent;
        row.LossBase = tx.LossBase;

        if (row.Entries.Count == 0)
        {
            var at = tx.Decision.DecidedAt ?? tx.RequestedAt;
            row.Entries.AddRange(tx.Entries.Select(e => new PlayerLedgerEntryRow
            {
                Id = Guid.NewGuid(), TenantId = tx.TenantId.Value, TransactionId = tx.Id, Holder = e.Holder.ToString(), ShiftId = e.ShiftId,
                TableCode = e.TableCode, Instrument = e.Instrument.ToString(), Currency = e.Currency, Amount = e.Amount, OccurredAt = at,
            }));
        }
    }

    public static PlayerAccountChangedV1 ToEvent(PlayerAccountTransaction tx, AccountChange change) => new(
        change.Id, change.Audit.CorrelationId, change.OccurredAt, tx.TenantId, change.Audit, tx.Id, tx.PlayerId, tx.Kind.ToString(), change.Kind.ToString(),
        tx.Instrument.ToString(), tx.Currency, tx.Amount, tx.ShiftId, tx.TableCode, tx.SecondApprovalRequired, tx.DiscountPercent, tx.LossBase,
        tx.Entries.Select(e => new AccountLineDto(e.Holder.ToString(), e.Instrument.ToString(), e.Currency, e.Amount)).ToList());
}

internal sealed class PlayerAccountQuery(FinanceDbContext db) : IPlayerAccountQuery
{
    public async Task<IReadOnlyList<DrawerAmount>> Balances(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var rows = await db.PlayerBalances.AsNoTracking()
            .Where(b => b.TenantId == tenantId.Value && b.PlayerId == playerId && b.Amount != 0)
            .OrderBy(b => b.Instrument).ThenBy(b => b.Currency)
            .ToListAsync(ct);
        return rows.Select(b => new DrawerAmount(Enum.Parse<Instrument>(b.Instrument), b.Currency, b.Amount)).ToList();
    }

    public async Task<IReadOnlyList<AccountTransactionView>> List(TenantId tenantId, Guid playerId, AccountTransactionFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.PlayerTransactions.AsNoTracking().Where(o => o.TenantId == tenantId.Value && o.PlayerId == playerId);
        if (filter.Kind is { } kind)
        {
            var name = kind.ToString();
            query = query.Where(o => o.Kind == name);
        }

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(o => o.RequestedAt < at || (o.RequestedAt == at && o.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(o => o.RequestedAt).ThenByDescending(o => o.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(o => new AccountTransactionView(
            o.Id, o.PlayerId, o.Kind, o.Status, o.Instrument, o.Currency, o.Amount, o.ShiftId, o.TableCode, o.Note, o.RequestedAt, o.RequestedBy,
            o.DecidedBy, o.DecidedAt, o.SecondApprovalRequired, o.DiscountPercent, o.LossBase)).ToList();
    }

    public async Task<AccountFlow> Flow(
        TenantId tenantId, Guid playerId, string currency, DateTimeOffset from, DateTimeOffset to, Guid? excludeId, CancellationToken ct)
    {
        var window = db.PlayerTransactions.AsNoTracking()
            .Where(t => t.TenantId == tenantId.Value && t.PlayerId == playerId && t.Currency == currency && t.RequestedAt >= from && t.RequestedAt < to);
        // Buy-in/cash-out akışı yalnız onaylı işlemleri sayar (Pending/Rejected akışı şişirmez veya azaltmaz); discount'ta bekleyen de sayılır.
        var approved = nameof(DecisionStatus.Approved);
        // Kripto alımı da oyuncunun kendi parasıyla girişidir (buy-in sayılır); marker kredidir ve sayılmaz.
        var buyIns = await window.Where(t => t.Status == approved && (t.Kind == nameof(AccountTransactionKind.BuyIn) || t.Kind == nameof(AccountTransactionKind.CryptoPurchase))).SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;
        var cashOuts = await window
            .Where(t => t.Status == approved && t.Kind == nameof(AccountTransactionKind.CashOut) && t.Instrument != nameof(Instrument.Cash))
            .SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;
        var discounts = await window
            .Where(t => t.Kind == nameof(AccountTransactionKind.Discount) && t.Status != nameof(DecisionStatus.Rejected) && (excludeId == null || t.Id != excludeId))
            .SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;
        return new AccountFlow(buyIns - cashOuts, discounts);
    }

    public async Task<AccountReconciliation> Reconcile(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sums = await db.Set<PlayerLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.OccurredAt >= from && e.OccurredAt < to)
            .GroupBy(e => new { e.Instrument, e.Currency, e.Holder })
            .Select(g => new { g.Key.Instrument, g.Key.Currency, g.Key.Holder, Total = g.Sum(e => e.Amount) })
            .ToListAsync(ct);
        var balances = await db.PlayerBalances.AsNoTracking()
            .Where(b => b.TenantId == tenantId.Value && b.Amount != 0)
            .GroupBy(b => new { b.Instrument, b.Currency })
            .Select(g => new AccountBalanceView(g.Key.Instrument, g.Key.Currency, g.Sum(b => b.Amount)))
            .ToListAsync(ct);
        // Bakiye tüm geçmişin türevidir: pencere başı bakiyesi saklanmadığından bakiye satırları pencereyle değil, TÜM ZAMANLAR oyuncu defter toplamıyla karşılaştırılır.
        var allTime = await db.Set<PlayerLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.Holder == nameof(AccountHolder.Player))
            .GroupBy(e => new { e.Instrument, e.Currency })
            .Select(g => new { g.Key.Instrument, g.Key.Currency, Total = g.Sum(e => e.Amount) })
            .ToListAsync(ct);
        var unapplied = await db.RejectedHands.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.Status == nameof(RejectedHandStatus.Retryable))
            .GroupBy(r => r.Currency)
            .Select(g => new { Currency = g.Key, Count = g.Count(), Total = g.Sum(r => r.ChipDelta) })
            .ToListAsync(ct);
        await transaction.CommitAsync(ct);

        var balancesMatchLedger =
            allTime.Where(l => l.Total != 0m).All(l => balances.Any(b => b.Instrument == l.Instrument && b.Currency == l.Currency && b.Amount == l.Total))
            && balances.All(b => allTime.Any(l => l.Instrument == b.Instrument && l.Currency == b.Currency && l.Total == b.Amount));

        var lines = sums.GroupBy(s => (s.Instrument, s.Currency))
            .OrderBy(g => g.Key.Instrument, StringComparer.Ordinal).ThenBy(g => g.Key.Currency, StringComparer.Ordinal)
            .Select(g =>
            {
                decimal Total(AccountHolder holder) => g.Where(s => s.Holder == holder.ToString()).Sum(s => s.Total);
                return new ReconciliationLine(
                    g.Key.Instrument, g.Key.Currency, Total(AccountHolder.Player), Total(AccountHolder.Drawer), Total(AccountHolder.Table),
                    Total(AccountHolder.Outside), Total(AccountHolder.House));
            })
            .ToList();
        return new AccountReconciliation(from, to, lines, balances.OrderBy(b => b.Instrument, StringComparer.Ordinal).ThenBy(b => b.Currency, StringComparer.Ordinal).ToList(), lines.All(l => l.Difference == 0m) && balancesMatchLedger && unapplied.Count == 0,
            unapplied.OrderBy(u => u.Currency, StringComparer.Ordinal).Select(u => new UnappliedHandLine(u.Currency, u.Count, u.Total)).ToList());
    }

    public async Task<decimal> TableChips(TenantId tenantId, string tableCode, string currency, CancellationToken ct) =>
        await db.Set<PlayerLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.Holder == nameof(AccountHolder.Table) && e.TableCode == tableCode
                && e.Instrument == nameof(Instrument.Chips) && e.Currency == currency)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

    public async Task<decimal> HandWinsBy(TenantId tenantId, UserId actor, string currency, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        await db.PlayerTransactions.AsNoTracking()
            .Where(t => t.TenantId == tenantId.Value && t.RequestedBy == actor.Value && t.Kind == nameof(AccountTransactionKind.HandResult)
                && t.Currency == currency && t.Amount > 0 && t.RequestedAt >= from && t.RequestedAt < to)
            .SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;
}
