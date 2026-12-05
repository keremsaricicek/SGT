using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Infrastructure.Persistence;

internal sealed class TargetRepository(ReportingDbContext db) : ITargetRepository
{
    private readonly Dictionary<Guid, TargetProposalRow> _tracked = [];

    public async Task<PerformanceTargetProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct)
    {
        var row = await db.TargetProposals.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == proposalId, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(PerformanceTargetProposal p)
    {
        var row = new TargetProposalRow
        {
            TenantId = p.TenantId.Value, Id = p.Id, Period = p.Period.ToString(), Kind = p.Kind.ToString(), Currency = p.Currency, Amount = p.Amount, Note = p.Note,
            RequestedBy = p.RequestAudit.Actor.Value, RequestTerminal = p.RequestAudit.Terminal, RequestReasonCode = p.RequestAudit.Reason.Value,
            RequestCorrelationId = p.RequestAudit.CorrelationId, RequestedAt = p.RequestedAt,
        };
        CopyDecision(p, row);
        db.TargetProposals.Add(row);
    }

    public Task<bool> HasPending(TenantId tenantId, TargetPeriod period, TargetKind kind, string currency, CancellationToken ct)
    {
        var (p, k, pending) = (period.ToString(), kind.ToString(), nameof(DecisionStatus.Pending));
        return db.TargetProposals.AsNoTracking().AnyAsync(
            r => r.TenantId == tenantId.Value && r.Period == p && r.Kind == k && r.Currency == currency && r.Status == pending, ct);
    }

    public void SaveDecision(PerformanceTargetProposal p) => CopyDecision(p, _tracked[p.Id]);

    public async Task<IReadOnlyList<ActiveTarget>> Active(TenantId tenantId, CancellationToken ct)
    {
        var approved = nameof(DecisionStatus.Approved);

        // Her (dönem, tür, para birimi) için en son onaylanan; seçim SQL'de yapılır (en çok 2 x 2 x 4 satır döner).
        var rows = await db.TargetProposals.AsNoTracking()
            .Where(p => p.TenantId == tenantId.Value && p.Status == approved
                && !db.TargetProposals.Any(o => o.TenantId == p.TenantId && o.Status == approved && o.Period == p.Period && o.Kind == p.Kind && o.Currency == p.Currency
                    && (o.DecidedAt > p.DecidedAt || (o.DecidedAt == p.DecidedAt && o.Id.CompareTo(p.Id) > 0))))
            .ToListAsync(ct);
        return rows
            .Select(r => new ActiveTarget(Enum.Parse<TargetPeriod>(r.Period), Enum.Parse<TargetKind>(r.Kind), r.Currency, r.Amount, r.DecidedAt!.Value))
            .ToList();
    }

    public async Task<IReadOnlyList<TargetProposalView>> List(TenantId tenantId, TargetProposalFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.TargetProposals.AsNoTracking().Where(p => p.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(p => p.Status == name);
        }

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(p => p.RequestedAt < at || (p.RequestedAt == at && p.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(p => p.RequestedAt).ThenByDescending(p => p.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(p => new TargetProposalView(
            p.Id, p.Period, p.Kind, p.Currency, p.Amount, p.Note, p.Status, p.RequestedAt, p.RequestedBy, p.DecidedBy, p.DecidedAt)).ToList();
    }

    private static void CopyDecision(PerformanceTargetProposal p, TargetProposalRow row)
    {
        row.Status = p.Decision.Status.ToString();
        row.DecidedBy = p.Decision.DecidedBy?.Value;
        row.DecidedAt = p.Decision.DecidedAt;
        row.DecisionTerminal = p.DecisionAudit?.Terminal;
        row.DecisionReasonCode = p.DecisionAudit?.Reason.Value;
        row.DecisionCorrelationId = p.DecisionAudit?.CorrelationId;
    }

    private static PerformanceTargetProposal ToDomain(TargetProposalRow r) =>
        PerformanceTargetProposal.Restore(
            r.Id, new TenantId(r.TenantId), Enum.Parse<TargetPeriod>(r.Period), Enum.Parse<TargetKind>(r.Kind), r.Currency, r.Amount, r.Note,
            new AuditContext(new UserId(r.RequestedBy), r.RequestTerminal, ReasonCode.Of(r.RequestReasonCode), r.RequestCorrelationId), r.RequestedAt,
            FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
            r.DecidedBy is { } who && r.DecisionTerminal is { } terminal && r.DecisionReasonCode is { } reason && r.DecisionCorrelationId is { } correlation
                ? new AuditContext(new UserId(who), terminal, ReasonCode.Of(reason), correlation)
                : null);
}

internal sealed class ReportingOutbox(ReportingDbContext db, IntegrationEventSerializer serializer) : IReportingOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(integrationEvent));
}

internal sealed class ReportingUnitOfWork(ReportingDbContext db) : IReportingUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Hedef önerisi başka bir kullanıcı tarafından değiştirildi.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı öneri aynı anda başka bir istekle eklendi.", e);
        }
    }
}

/// <summary>Salon anlık görüntüsünü GamingFloor Contracts sorgusundan kurar (Spec 030 KK4); masalar sayfa sayfa okunur.</summary>
internal sealed class GamingFloorLiveSource(ILiveFloorQuery query) : ILiveFloorSource
{
    private const int PageSize = 200;
    private const int MaxTables = 1000;

    public async Task<LiveFloorSnapshot?> Snapshot(TenantId tenantId, CancellationToken ct)
    {
        var tables = new List<LiveTableState>();
        for (var page = 1; tables.Count < MaxTables; page++)
        {
            var result = await query.OpenTables(tenantId, page, PageSize, ct);
            tables.AddRange(result.Items.Select(t => new LiveTableState(t.TableCode, t.Currency, t.Seats, t.Players, t.ChipsInFront, t.PlayedAmount)));
            if (result.Items.Count == 0 || tables.Count >= result.Total)
            {
                break;
            }
        }

        var slots = await query.Slots(tenantId, ct);
        return new LiveFloorSnapshot(tables, slots.Total, slots.Playing, slots.Idle, slots.Offline);
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<ReportingDbContext>
{
    public ReportingDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ReportingDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", ReportingDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
