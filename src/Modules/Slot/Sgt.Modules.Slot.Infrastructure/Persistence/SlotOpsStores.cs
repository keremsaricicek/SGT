using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Infrastructure.Persistence;

internal static class OpsMapping
{
    public static AuditContext Audit(Guid actor, string terminal, string reason, Guid correlation) => new(new UserId(actor), terminal, ReasonCode.Of(reason), correlation);

    public static AuditContext? AuditOrNull(Guid? actor, string? terminal, string? reason, Guid? correlation) =>
        actor is null ? null : Audit(actor.Value, terminal!, reason!, correlation!.Value);

    public static HandpayRow ToRow(Handpay h)
    {
        var row = new HandpayRow
        {
            TenantId = h.TenantId.Value, Id = h.Id, AssetNumber = h.AssetNumber, Kind = h.Kind.ToString(), Currency = h.Gross.Currency, GrossAmount = h.Gross.Amount,
            TaxPercent = h.TaxPercent, TaxAmount = h.TaxAmount, PlayerId = h.PlayerId, OccurredAt = h.OccurredAt, Note = h.Note, RequestedBy = h.RequestAudit.Actor.Value,
            RequestedTerminal = h.RequestAudit.Terminal, RequestedReasonCode = h.RequestAudit.Reason.Value, RequestedCorrelationId = h.RequestAudit.CorrelationId,
            RequestedAt = h.RequestedAt,
        };
        CopyDecision(h, row);
        return row;
    }

    public static void CopyDecision(Handpay h, HandpayRow r)
    {
        r.Status = h.Status.ToString();
        r.DecidedBy = h.Decision.DecidedBy?.Value;
        r.DecidedAt = h.Decision.DecidedAt;
        r.DecidedTerminal = h.DecisionAudit?.Terminal;
        r.DecidedReasonCode = h.DecisionAudit?.Reason.Value;
        r.DecidedCorrelationId = h.DecisionAudit?.CorrelationId;
        r.PaidAt = h.PaidAt;
    }

    public static Handpay ToDomain(HandpayRow r)
    {
        var status = r.Status == "Pending" ? DecisionStatus.Pending : r.Status == "Rejected" ? DecisionStatus.Rejected : DecisionStatus.Approved;
        return Handpay.Restore(
            r.Id, new TenantId(r.TenantId), r.AssetNumber, Enum.Parse<HandpayKind>(r.Kind), Money.Of(r.GrossAmount, r.Currency),
            r.TaxPercent, r.TaxAmount, r.PlayerId, r.OccurredAt, r.Note, Audit(r.RequestedBy, r.RequestedTerminal, r.RequestedReasonCode, r.RequestedCorrelationId),
            r.RequestedAt, FourEyesDecision.Restore(new UserId(r.RequestedBy), status, r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
            AuditOrNull(r.DecidedBy, r.DecidedTerminal, r.DecidedReasonCode, r.DecidedCorrelationId), r.PaidAt);
    }

    public static DropCountRow ToRow(SlotDropCount c) => new()
    {
        TenantId = c.TenantId.Value, Id = c.Id, MachineId = c.MachineId, AssetNumber = c.AssetNumber, Currency = c.Currency, BusinessDate = c.BusinessDate,
        Counted = c.Counted, MeterDrop = c.MeterDrop, PreviousMeterDrop = c.PreviousMeterDrop, Variance = c.Variance, OverThreshold = c.OverThreshold, Note = c.Note,
        ActorId = c.Audit.Actor.Value, Terminal = c.Audit.Terminal, ReasonCode = c.Audit.Reason.Value, CorrelationId = c.Audit.CorrelationId, CountedAt = c.CountedAt,
    };

    public static SlotDropCount ToDomain(DropCountRow r) => new(
        r.Id, new TenantId(r.TenantId), r.MachineId, r.AssetNumber, r.Currency, r.BusinessDate, r.Counted, r.MeterDrop, r.PreviousMeterDrop, r.Variance, r.OverThreshold,
        r.Note, Audit(r.ActorId, r.Terminal, r.ReasonCode, r.CorrelationId), r.CountedAt);

    public static DropReversalRow ToRow(DropCountReversal d)
    {
        var row = new DropReversalRow
        {
            TenantId = d.TenantId.Value, Id = d.Id, CountId = d.CountId, Note = d.Note, RequestedBy = d.RequestAudit.Actor.Value, RequestedTerminal = d.RequestAudit.Terminal,
            RequestedReasonCode = d.RequestAudit.Reason.Value, RequestedCorrelationId = d.RequestAudit.CorrelationId, RequestedAt = d.RequestedAt,
        };
        CopyDecision(d, row);
        return row;
    }

    public static void CopyDecision(DropCountReversal d, DropReversalRow r)
    {
        r.Status = d.Decision.Status.ToString();
        r.DecidedBy = d.Decision.DecidedBy?.Value;
        r.DecidedAt = d.Decision.DecidedAt;
        r.DecidedTerminal = d.DecisionAudit?.Terminal;
        r.DecidedReasonCode = d.DecisionAudit?.Reason.Value;
        r.DecidedCorrelationId = d.DecisionAudit?.CorrelationId;
    }

    public static DropCountReversal ToDomain(DropReversalRow r) => DropCountReversal.Restore(
        r.Id, new TenantId(r.TenantId), r.CountId, r.Note, Audit(r.RequestedBy, r.RequestedTerminal, r.RequestedReasonCode, r.RequestedCorrelationId), r.RequestedAt,
        FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
        AuditOrNull(r.DecidedBy, r.DecidedTerminal, r.DecidedReasonCode, r.DecidedCorrelationId));

    public static SessionRow ToRow(SlotSession s) => new()
    {
        TenantId = s.TenantId.Value, Id = s.Id, PlayerId = s.PlayerId, MachineId = s.MachineId, AssetNumber = s.AssetNumber, Currency = s.Currency,
        TheoreticalHold = s.TheoreticalHold, StartedAt = s.StartedAt, StartCoinIn = s.StartMeters.CoinIn, StartCoinOut = s.StartMeters.CoinOut,
        StartJackpot = s.StartMeters.Jackpot, StartGames = s.StartMeters.GamesPlayed, StartDrop = s.StartMeters.Drop, StartActorId = s.StartAudit.Actor.Value,
        StartTerminal = s.StartAudit.Terminal, StartReasonCode = s.StartAudit.Reason.Value, StartCorrelationId = s.StartAudit.CorrelationId,
    };

    public static void CopyEnd(SlotSession s, SessionRow r)
    {
        r.EndedAt = s.EndedAt;
        r.EndCoinIn = s.EndMeters?.CoinIn;
        r.EndCoinOut = s.EndMeters?.CoinOut;
        r.EndJackpot = s.EndMeters?.Jackpot;
        r.EndGames = s.EndMeters?.GamesPlayed;
        r.EndDrop = s.EndMeters?.Drop;
        r.EndActorId = s.EndAudit?.Actor.Value;
        r.EndTerminal = s.EndAudit?.Terminal;
        r.EndReasonCode = s.EndAudit?.Reason.Value;
        r.EndCorrelationId = s.EndAudit?.CorrelationId;
    }

    public static SlotSession ToDomain(SessionRow r) => SlotSession.Restore(
        r.Id, new TenantId(r.TenantId), r.PlayerId, r.MachineId, r.AssetNumber, r.Currency, r.TheoreticalHold, r.StartedAt,
        new SlotMeters(r.StartCoinIn, r.StartCoinOut, r.StartJackpot, r.StartGames, r.StartDrop), Audit(r.StartActorId, r.StartTerminal, r.StartReasonCode, r.StartCorrelationId),
        r.EndedAt, r.EndedAt is null ? null : new SlotMeters(r.EndCoinIn!.Value, r.EndCoinOut!.Value, r.EndJackpot!.Value, r.EndGames!.Value, r.EndDrop!.Value),
        AuditOrNull(r.EndActorId, r.EndTerminal, r.EndReasonCode, r.EndCorrelationId));
}

internal sealed class HandpayRepository(SlotDbContext db) : IHandpayRepository
{
    private readonly Dictionary<Guid, HandpayRow> _tracked = [];

    public async Task<Handpay?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Handpays.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return OpsMapping.ToDomain(row);
    }

    public async Task<IReadOnlyList<Handpay>> List(TenantId tenantId, HandpayStatus? status, int take, CancellationToken ct)
    {
        var name = status?.ToString();
        return (await db.Handpays.AsNoTracking().Where(r => r.TenantId == tenantId.Value && (name == null || r.Status == name))
            .OrderByDescending(r => r.RequestedAt).ThenBy(r => r.Id).Take(take).ToListAsync(ct)).Select(OpsMapping.ToDomain).ToList();
    }

    public void Add(Handpay handpay)
    {
        var row = OpsMapping.ToRow(handpay);
        db.Handpays.Add(row);
        _tracked[handpay.Id] = row;
    }

    public void Update(Handpay handpay)
    {
        if (_tracked.TryGetValue(handpay.Id, out var row))
        {
            OpsMapping.CopyDecision(handpay, row);
        }
    }
}

internal sealed class DropCountRepository(SlotDbContext db) : IDropCountRepository
{
    private readonly Dictionary<Guid, DropReversalRow> _tracked = [];

    public async Task<SlotDropCount?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.DropCounts.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return row is null ? null : OpsMapping.ToDomain(row);
    }

    public Task<decimal?> LatestValidMeterDrop(TenantId tenantId, Guid machineId, CancellationToken ct) =>
        db.DropCounts.AsNoTracking()
            .Where(c => c.TenantId == tenantId.Value && c.MachineId == machineId
                && !db.DropReversals.Any(v => v.TenantId == c.TenantId && v.CountId == c.Id && v.Status == "Approved"))
            .OrderByDescending(c => c.CountedAt).ThenByDescending(c => c.Id).Select(c => (decimal?)c.MeterDrop).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<DropCountEntry>> List(TenantId tenantId, Guid? machineId, int take, CancellationToken ct)
    {
        var rows = await db.DropCounts.AsNoTracking().Where(c => c.TenantId == tenantId.Value && (machineId == null || c.MachineId == machineId))
            .OrderByDescending(c => c.CountedAt).ThenBy(c => c.Id).Take(take)
            .Select(c => new
            {
                Row = c,
                Reversed = db.DropReversals.Any(v => v.TenantId == c.TenantId && v.CountId == c.Id && v.Status == "Approved"),
            }).ToListAsync(ct);
        return rows.Select(x => new DropCountEntry(OpsMapping.ToDomain(x.Row), x.Reversed)).ToList();
    }

    public void Add(SlotDropCount count) => db.DropCounts.Add(OpsMapping.ToRow(count));

    public async Task<DropCountReversal?> GetReversal(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.DropReversals.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return OpsMapping.ToDomain(row);
    }

    public Task<bool> HasActiveReversal(TenantId tenantId, Guid countId, CancellationToken ct) =>
        db.DropReversals.AnyAsync(r => r.TenantId == tenantId.Value && r.CountId == countId && r.Status != "Rejected", ct);

    public async Task<IReadOnlyList<DropCountReversal>> ListPendingReversals(TenantId tenantId, int take, CancellationToken ct) =>
        (await db.DropReversals.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.Status == "Pending").OrderBy(r => r.RequestedAt).Take(take).ToListAsync(ct))
        .Select(OpsMapping.ToDomain).ToList();

    public void AddReversal(DropCountReversal reversal)
    {
        var row = OpsMapping.ToRow(reversal);
        db.DropReversals.Add(row);
        _tracked[reversal.Id] = row;
    }

    public void UpdateReversal(DropCountReversal reversal)
    {
        if (_tracked.TryGetValue(reversal.Id, out var row))
        {
            OpsMapping.CopyDecision(reversal, row);
        }
    }
}

internal sealed class SlotSessionRepository(SlotDbContext db) : ISlotSessionRepository
{
    private readonly Dictionary<Guid, SessionRow> _tracked = [];

    public async Task<SlotSession?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Sessions.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return OpsMapping.ToDomain(row);
    }

    public Task<bool> MachineHasOpen(TenantId tenantId, Guid machineId, CancellationToken ct) =>
        db.Sessions.AnyAsync(r => r.TenantId == tenantId.Value && r.MachineId == machineId && r.EndedAt == null, ct);

    public Task<bool> PlayerHasOpen(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        db.Sessions.AnyAsync(r => r.TenantId == tenantId.Value && r.PlayerId == playerId && r.EndedAt == null, ct);

    public async Task<IReadOnlyList<SlotSession>> List(TenantId tenantId, bool openOnly, Guid? playerId, int take, CancellationToken ct) =>
        (await db.Sessions.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && (!openOnly || r.EndedAt == null) && (playerId == null || r.PlayerId == playerId))
            .OrderByDescending(r => r.StartedAt).ThenBy(r => r.Id).Take(take).ToListAsync(ct)).Select(OpsMapping.ToDomain).ToList();

    public void Add(SlotSession session)
    {
        var row = OpsMapping.ToRow(session);
        db.Sessions.Add(row);
        _tracked[session.Id] = row;
    }

    public void Update(SlotSession session)
    {
        if (_tracked.TryGetValue(session.Id, out var row))
        {
            OpsMapping.CopyEnd(session, row);
        }
    }
}

internal sealed class VendorMapRepository(SlotDbContext db) : IVendorMapRepository
{
    public async Task<VendorMachineMap?> Get(TenantId tenantId, string source, string vendorMachineId, CancellationToken ct)
    {
        var r = await db.VendorMaps.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Source == source && x.VendorMachineId == vendorMachineId, ct);
        return r is null ? null : ToDomain(r);
    }

    public async Task<IReadOnlyList<VendorMachineMap>> List(TenantId tenantId, string source, int take, CancellationToken ct) =>
        (await db.VendorMaps.AsNoTracking().Where(x => x.TenantId == tenantId.Value && x.Source == source).OrderBy(x => x.VendorMachineId).Take(take).ToListAsync(ct))
        .Select(ToDomain).ToList();

    public void Upsert(VendorMachineMap map, bool exists)
    {
        var row = new VendorMapRow
        {
            TenantId = map.TenantId.Value, Source = map.Source, VendorMachineId = map.VendorMachineId, AssetNumber = map.AssetNumber, ActorId = map.Audit.Actor.Value,
            Terminal = map.Audit.Terminal, ReasonCode = map.Audit.Reason.Value, CorrelationId = map.Audit.CorrelationId, MappedAt = map.MappedAt,
        };
        if (exists)
        {
            db.VendorMaps.Update(row);
        }
        else
        {
            db.VendorMaps.Add(row);
        }
    }

    private static VendorMachineMap ToDomain(VendorMapRow r) =>
        new(new TenantId(r.TenantId), r.Source, r.VendorMachineId, r.AssetNumber, OpsMapping.Audit(r.ActorId, r.Terminal, r.ReasonCode, r.CorrelationId), r.MappedAt);
}

internal sealed class SourceIngestLog(SlotDbContext db) : ISourceIngestLog
{
    public Task<bool> Exists(TenantId tenantId, string source, string reference, CancellationToken ct) =>
        db.SourceIngests.AnyAsync(x => x.TenantId == tenantId.Value && x.Source == source && x.Reference == reference, ct);

    public void Add(TenantId tenantId, string source, string reference, DateTimeOffset at) =>
        db.SourceIngests.Add(new SourceIngestRow { TenantId = tenantId.Value, Source = source, Reference = reference, IngestedAt = at });
}

internal sealed class SlotInbox(SlotDbContext db, IClock clock) : EfInbox<SlotDbContext>(db, clock), ISlotInbox;
