using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

/// <summary>Masa durumu GamingFloor sözleşmesinden, chip/plak stoğu ana kasa defterinin Table satırlarından okunur (stok = fill − credit).</summary>
internal sealed class TableLookup(ITableDirectoryQuery directory, FinanceDbContext db) : ITableLookup
{
    public async Task<TableContext?> Get(TenantId tenantId, string tableCode, CancellationToken ct)
    {
        var info = await directory.Find(tenantId, tableCode, ct);
        if (info is null)
        {
            return null;
        }

        var rows = await db.Set<VaultLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.Account == nameof(LedgerAccount.Table) && e.TableCode == info.Code)
            .GroupBy(e => new { e.Instrument, e.Currency })
            .Select(g => new { g.Key.Instrument, g.Key.Currency, Total = g.Sum(e => e.Amount) })
            .ToListAsync(ct);
        var stock = new TableStock(rows.ToDictionary(r => (Enum.Parse<Instrument>(r.Instrument), r.Currency), r => r.Total));
        return new TableContext(info.Code, info.Currency, info.IsActive, info.IsOpen, stock);
    }

    public async Task<bool> Exists(TenantId tenantId, string tableCode, CancellationToken ct) => await directory.Find(tenantId, tableCode, ct) is not null;
}

internal sealed class DropSessionRepository(FinanceDbContext db, IntegrationEventSerializer serializer) : IDropSessionRepository
{
    public async Task<DropCountSession?> Get(TenantId tenantId, Guid sessionId, CancellationToken ct)
    {
        var r = await db.Set<DropSessionRow>().AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Id == sessionId, ct);
        return r is null ? null : ToDomain(r);
    }

    public async Task<DropCountSession?> GetOpen(TenantId tenantId, CancellationToken ct)
    {
        var r = await db.Set<DropSessionRow>().AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Status == "Open", ct);
        return r is null ? null : ToDomain(r);
    }

    public async Task Lock(TenantId tenantId, Guid sessionId, CancellationToken ct)
    {
        // Satır kilidi açık transaction'a bağlıdır; FinanceUnitOfWork.Commit aynı transaction'ı yazımla birlikte tamamlar.
        await db.Database.BeginTransactionAsync(ct);
        var tenant = tenantId.Value;
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM finance.drop_count_sessions WHERE tenant_id = {tenant} AND id = {sessionId} FOR UPDATE", ct);
    }

    public void Add(DropCountSession s)
    {
        ArgumentNullException.ThrowIfNull(s);
        db.Set<DropSessionRow>().Add(new DropSessionRow
        {
            TenantId = s.TenantId.Value, Id = s.Id, BusinessDate = s.BusinessDate, Status = s.Status.ToString(), OpenedAt = s.OpenedAt, OpenedBy = s.OpenAudit.Actor.Value,
            OpenedTerminal = s.OpenAudit.Terminal, OpenedReasonCode = s.OpenAudit.Reason.Value, OpenedCorrelationId = s.OpenAudit.CorrelationId,
        });
        Publish(s);
    }

    public async Task MarkClosed(DropCountSession s, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(s);
        var row = await db.Set<DropSessionRow>().SingleOrDefaultAsync(r => r.TenantId == s.TenantId.Value && r.Id == s.Id, ct);
        if (row is null || row.Status != nameof(DropSessionStatus.Open))
        {
            throw new ConcurrencyConflictException("Sayım oturumu aynı anda başka bir istekle kapatıldı; güncel durumla yeniden deneyin.");
        }

        row.Status = nameof(DropSessionStatus.Closed);
        row.ClosedAt = s.ClosedAt;
        row.ClosedBy = s.CloseAudit!.Actor.Value;
        row.ClosedTerminal = s.CloseAudit.Terminal;
        row.ClosedReasonCode = s.CloseAudit.Reason.Value;
        row.ClosedCorrelationId = s.CloseAudit.CorrelationId;
        Publish(s);
    }

    private void Publish(DropCountSession s)
    {
        foreach (var c in s.PendingChanges)
        {
            db.Set<OutboxMessage>().Add(serializer.ToOutbox(new DropCountSessionChangedV1(c.Id, c.Audit.CorrelationId, c.OccurredAt, s.TenantId, c.Audit, s.Id, s.BusinessDate, c.Kind.ToString())));
        }

        s.ClearPendingChanges();
    }

    private static DropCountSession ToDomain(DropSessionRow r) => DropCountSession.Restore(
        r.Id, new TenantId(r.TenantId), r.BusinessDate, Enum.Parse<DropSessionStatus>(r.Status),
        new AuditContext(new UserId(r.OpenedBy), r.OpenedTerminal, ReasonCode.Of(r.OpenedReasonCode), r.OpenedCorrelationId), r.OpenedAt,
        r.ClosedBy is { } by && r.ClosedTerminal is { } term && r.ClosedReasonCode is { } reason && r.ClosedCorrelationId is { } corr
            ? new AuditContext(new UserId(by), term, ReasonCode.Of(reason), corr)
            : null,
        r.ClosedAt);
}

internal sealed class TableOpsQuery(FinanceDbContext db) : ITableOpsQuery
{
    public async Task<IReadOnlyList<VaultOperationView>> ListOperations(TenantId tenantId, TableOpsFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var kinds = filter.Kinds.Select(k => k.ToString()).ToList();
        var query = db.VaultOperations.AsNoTracking().Where(o => o.TenantId == tenantId.Value && kinds.Contains(o.Kind));
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(o => o.Status == name);
        }

        if (filter.DropSessionId is { } sessionId)
        {
            query = query.Where(o => o.DropSessionId == sessionId);
        }

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(o => o.RequestedAt < at || (o.RequestedAt == at && o.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(o => o.RequestedAt).ThenByDescending(o => o.Id).Take(filter.Take)
            .Include(o => o.Lines).Include(o => o.CountResults).AsSplitQuery().ToListAsync(ct);
        return rows.Select(o => new VaultOperationView(
            o.Id, o.Kind, o.Status, o.ShiftId,
            o.Lines.OrderBy(l => l.Instrument).ThenBy(l => l.Currency).Select(l => new VaultLineView(l.Instrument, l.Currency, l.Amount)).ToList(),
            o.Note, o.RequestedAt, o.RequestedBy, o.DecidedBy, o.DecidedAt, o.SecondApprovalRequired,
            o.CountResults.OrderBy(c => c.Instrument).ThenBy(c => c.Currency).Select(c => new VaultCountView(c.Instrument, c.Currency, c.Expected, c.Counted, c.Counted - c.Expected)).ToList(),
            o.TableCode, o.DropSessionId, o.ReversesId, o.VarianceFlagged,
            o.Lines.Where(l => l.Expected != null).OrderBy(l => l.Instrument).ThenBy(l => l.Currency).Select(l => new VaultLineView(l.Instrument, l.Currency, l.Expected!.Value)).ToList())).ToList();
    }

    public async Task<IReadOnlyList<TableStockLine>> Stock(TenantId tenantId, CancellationToken ct) =>
        (await db.Set<VaultLedgerEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.Account == nameof(LedgerAccount.Table))
            .GroupBy(e => new { e.TableCode, e.Instrument, e.Currency })
            .Select(g => new { g.Key.TableCode, g.Key.Instrument, g.Key.Currency, Total = g.Sum(e => e.Amount) })
            .Where(x => x.Total != 0)
            .ToListAsync(ct))
        .OrderBy(x => x.TableCode, StringComparer.Ordinal).ThenBy(x => x.Instrument, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal)
        .Select(x => new TableStockLine(x.TableCode!, x.Instrument, x.Currency, x.Total)).ToList();

    public Task<bool> DropCounted(TenantId tenantId, Guid sessionId, string tableCode, CancellationToken ct) =>
        db.VaultOperations.AsNoTracking().AnyAsync(
            o => o.TenantId == tenantId.Value && o.DropSessionId == sessionId && o.TableCode == tableCode && o.Kind == nameof(VaultOperationKind.TableDrop) && o.Status != "Rejected"
                && !db.VaultOperations.Any(c => c.TenantId == o.TenantId && c.ReversesId == o.Id && c.Status == "Approved"), ct);

    public Task<bool> CorrectionExists(TenantId tenantId, Guid originalId, CancellationToken ct) =>
        db.VaultOperations.AsNoTracking().AnyAsync(o => o.TenantId == tenantId.Value && o.ReversesId == originalId && o.Status != "Rejected", ct);

    public Task<int> PendingDropEntries(TenantId tenantId, Guid sessionId, CancellationToken ct) =>
        db.VaultOperations.AsNoTracking().CountAsync(o => o.TenantId == tenantId.Value && o.DropSessionId == sessionId && o.Status == "Pending", ct);

    public async Task<IReadOnlyList<DropSessionView>> ListSessions(TenantId tenantId, DateTimeOffset? beforeOpenedAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.Set<DropSessionRow>().AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (beforeOpenedAt is { } at && beforeId is { } id)
        {
            query = query.Where(r => r.OpenedAt < at || (r.OpenedAt == at && r.Id.CompareTo(id) < 0));
        }

        var sessions = await query.OrderByDescending(r => r.OpenedAt).ThenByDescending(r => r.Id).Take(take).ToListAsync(ct);
        var ids = sessions.Select(s => s.Id).ToList();
        var ops = await db.VaultOperations.AsNoTracking()
            .Where(o => o.TenantId == tenantId.Value && o.DropSessionId != null && ids.Contains(o.DropSessionId.Value) && o.Status != "Rejected")
            .Include(o => o.CountResults).AsSplitQuery().ToListAsync(ct);
        var corrected = ops.Where(o => o.Kind == nameof(VaultOperationKind.TableDropCorrection) && o.Status == "Approved").Select(o => o.ReversesId).ToHashSet();

        return sessions.Select(s =>
        {
            var entries = ops.Where(o => o.DropSessionId == s.Id && o.Kind == nameof(VaultOperationKind.TableDrop)).ToList();
            var live = entries.Where(o => o.Status == "Approved" && !corrected.Contains(o.Id)).ToList();
            var totals = live.SelectMany(o => o.CountResults.Select(c => (o, c))).GroupBy(x => x.c.Currency).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new DropSessionTotal(
                    g.Key, g.Sum(x => x.c.Expected), g.Sum(x => x.c.Counted), g.Sum(x => x.c.Counted - x.c.Expected), g.Count(x => x.o.VarianceFlagged && DropVariancePolicy.IsFlagged(x.c.Currency, x.c.Counted - x.c.Expected))))
                .ToList();
            return new DropSessionView(
                s.Id, s.BusinessDate, s.Status, s.OpenedAt, s.OpenedBy, s.ClosedAt, s.ClosedBy, live.Count,
                ops.Count(o => o.DropSessionId == s.Id && o.Status == "Pending"), totals);
        }).ToList();
    }
}

/// <summary>GamingFloor'un masa win hesabı için onaylı fill/credit (onay zamanı aralığı) ve iş gününe bağlı net drop toplamları.</summary>
internal sealed class TableFlowQuery(FinanceDbContext db) : ITableFlowQuery
{
    public async Task<TableFlowDto> Flow(TenantId tenantId, string tableCode, string currency, DateTimeOffset from, DateTimeOffset to, DateOnly dropDate, CancellationToken ct)
    {
        var code = VaultOperation.NormalizeCode(tableCode);
        var start = from;
        var end = to;
        var movements = await (
            from e in db.Set<VaultLedgerEntryRow>().AsNoTracking()
            join o in db.VaultOperations.AsNoTracking() on new { e.TenantId, Id = e.OperationId } equals new { o.TenantId, o.Id }
            where e.TenantId == tenantId.Value && e.Account == "Table" && e.TableCode == code && e.Currency == currency && o.DecidedAt >= start && o.DecidedAt < end
            group e by o.Kind into g
            select new { Kind = g.Key, Total = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var drop = await (
            from e in db.Set<VaultLedgerEntryRow>().AsNoTracking()
            join o in db.VaultOperations.AsNoTracking() on new { e.TenantId, Id = e.OperationId } equals new { o.TenantId, o.Id }
            join s in db.Set<DropSessionRow>().AsNoTracking() on new { o.TenantId, Id = o.DropSessionId!.Value } equals new { s.TenantId, s.Id }
            where e.TenantId == tenantId.Value && e.Account == "Drop" && e.TableCode == code && e.Currency == currency && s.BusinessDate == dropDate
            select e.Amount).SumAsync(x => (decimal?)x, ct) ?? 0m;
        return new TableFlowDto(
            code, currency, movements.Where(m => m.Kind == nameof(VaultOperationKind.TableFill)).Sum(m => m.Total),
            -movements.Where(m => m.Kind == nameof(VaultOperationKind.TableCredit)).Sum(m => m.Total), -drop);
    }
}
