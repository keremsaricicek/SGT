using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Infrastructure.Persistence;

internal static class SlotMapping
{
    public static SlotMachine ToDomain(SlotMachineRow r) => SlotMachine.Restore(
        r.Id, new TenantId(r.TenantId), r.AssetNumber, r.Location, r.Brand, r.Model, r.Denomination, r.Currency, r.TheoreticalHoldPercent, r.LastReadAt,
        r.LastReadAt is null ? null : new SlotMeters(r.LastCoinIn ?? 0, r.LastCoinOut ?? 0, r.LastJackpot ?? 0, r.LastGamesPlayed ?? 0, r.LastCashDrop ?? 0), r.Version);

    public static void CopyLastState(SlotMachine m, SlotMachineRow r)
    {
        r.LastReadAt = m.LastReadAt;
        r.LastCoinIn = m.LastMeters?.CoinIn;
        r.LastCoinOut = m.LastMeters?.CoinOut;
        r.LastJackpot = m.LastMeters?.Jackpot;
        r.LastGamesPlayed = m.LastMeters?.GamesPlayed;
        r.LastCashDrop = m.LastMeters?.Drop;
    }

    public static SlotMachineRow ToRow(SlotMachine m)
    {
        var row = new SlotMachineRow
        {
            Id = m.Id, TenantId = m.TenantId.Value, AssetNumber = m.AssetNumber, Location = m.Location, Brand = m.Brand, Model = m.Model,
            Denomination = m.Denomination, Currency = m.Currency, TheoreticalHoldPercent = m.TheoreticalHoldPercent,
        };
        CopyLastState(m, row);
        return row;
    }

    public static MeterReadingRow ToRow(TenantId tenantId, RecordedReading x) => new()
    {
        Id = x.Reading.Id, TenantId = tenantId.Value, MachineId = x.MachineId, ReadAt = x.Reading.ReadAt,
        CoinIn = x.Reading.Meters.CoinIn, CoinOut = x.Reading.Meters.CoinOut, Jackpot = x.Reading.Meters.Jackpot,
        GamesPlayed = x.Reading.Meters.GamesPlayed, CashDrop = x.Reading.Meters.Drop,
        DeltaCoinIn = x.Delta.CoinIn, DeltaCoinOut = x.Delta.CoinOut, DeltaJackpot = x.Delta.Jackpot,
        DeltaGamesPlayed = x.Delta.GamesPlayed, DeltaCashDrop = x.Delta.Drop,
        Method = x.Reading.Method.ToString(), Reference = x.Reading.Reference, IsReset = x.Reading.IsReset, Note = x.Reading.Note,
        ActorId = x.Reading.Audit.Actor.Value, Terminal = x.Reading.Audit.Terminal, ReasonCode = x.Reading.Audit.Reason.Value,
        CorrelationId = x.Reading.Audit.CorrelationId,
    };

    public static RecordedReading ToDomain(MeterReadingRow r) => new(
        r.MachineId,
        new MeterReading(
            r.Id, r.ReadAt, new SlotMeters(r.CoinIn, r.CoinOut, r.Jackpot, r.GamesPlayed, r.CashDrop), Enum.Parse<ReadingMethod>(r.Method), r.Reference,
            r.IsReset, r.Note, new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId)),
        new SlotMeters(r.DeltaCoinIn, r.DeltaCoinOut, r.DeltaJackpot, r.DeltaGamesPlayed, r.DeltaCashDrop));

    public static MeterAdjustmentRow ToRow(MeterAdjustment a) => new()
    {
        Id = a.Id, TenantId = a.TenantId.Value, MachineId = a.MachineId, BusinessDate = a.BusinessDate,
        DeltaCoinIn = a.Delta.CoinIn, DeltaCoinOut = a.Delta.CoinOut, DeltaJackpot = a.Delta.Jackpot, DeltaGamesPlayed = a.Delta.GamesPlayed, DeltaCashDrop = a.Delta.Drop,
        Note = a.Note, Reference = a.Reference, At = a.At,
        ActorId = a.Audit.Actor.Value, Terminal = a.Audit.Terminal, ReasonCode = a.Audit.Reason.Value, CorrelationId = a.Audit.CorrelationId,
    };

    public static MeterAdjustment ToDomain(MeterAdjustmentRow r) => new(
        r.Id, new TenantId(r.TenantId), r.MachineId, r.BusinessDate, new SlotMeters(r.DeltaCoinIn, r.DeltaCoinOut, r.DeltaJackpot, r.DeltaGamesPlayed, r.DeltaCashDrop),
        r.Note, r.Reference, new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.At);

    public static IncidentRow ToRow(MachineIncident i) => new()
    {
        Id = i.Id, TenantId = i.TenantId.Value, MachineId = i.MachineId, Kind = i.Kind.ToString(), Description = i.Description, Reference = i.Reference,
        OpenedAt = i.OpenedAt, OpenedActorId = i.OpenedBy.Actor.Value, OpenedTerminal = i.OpenedBy.Terminal, OpenedReasonCode = i.OpenedBy.Reason.Value,
        OpenedCorrelationId = i.OpenedBy.CorrelationId,
    };

    public static void CopyClosure(MachineIncident i, IncidentRow r)
    {
        r.ClosedAt = i.ClosedAt;
        r.Resolution = i.Resolution;
        r.ClosedActorId = i.ClosedBy?.Actor.Value;
        r.ClosedTerminal = i.ClosedBy?.Terminal;
        r.ClosedReasonCode = i.ClosedBy?.Reason.Value;
        r.ClosedCorrelationId = i.ClosedBy?.CorrelationId;
    }

    public static MachineIncident ToDomain(IncidentRow r) => MachineIncident.Restore(
        r.Id, new TenantId(r.TenantId), r.MachineId, Enum.Parse<IncidentKind>(r.Kind), r.Description, r.OpenedAt, r.Reference,
        new AuditContext(new UserId(r.OpenedActorId), r.OpenedTerminal, ReasonCode.Of(r.OpenedReasonCode), r.OpenedCorrelationId),
        r.ClosedAt, r.Resolution,
        r.ClosedAt is null ? null : new AuditContext(new UserId(r.ClosedActorId!.Value), r.ClosedTerminal!, ReasonCode.Of(r.ClosedReasonCode!), r.ClosedCorrelationId!.Value));

    public static StateCorrectionRow ToRow(StateCorrection c)
    {
        var row = new StateCorrectionRow
        {
            Id = c.Id, TenantId = c.TenantId.Value, MachineId = c.MachineId, NewLastReadAt = c.NewLastReadAt,
            CoinIn = c.NewMeters.CoinIn, CoinOut = c.NewMeters.CoinOut, Jackpot = c.NewMeters.Jackpot, GamesPlayed = c.NewMeters.GamesPlayed, CashDrop = c.NewMeters.Drop,
            SupersedesReadings = c.SupersedesReadings, ExpiresAt = c.ExpiresAt, MachineVersion = c.Snapshot.Version,
            PrevLastReadAt = c.Snapshot.LastReadAt, PrevCoinIn = c.Snapshot.LastMeters?.CoinIn, PrevCoinOut = c.Snapshot.LastMeters?.CoinOut,
            PrevJackpot = c.Snapshot.LastMeters?.Jackpot, PrevGamesPlayed = c.Snapshot.LastMeters?.GamesPlayed, PrevCashDrop = c.Snapshot.LastMeters?.Drop,
            Note = c.Note, Reference = c.Reference, RequestedAt = c.RequestedAt, RequestedBy = c.RequestAudit.Actor.Value,
            RequestedTerminal = c.RequestAudit.Terminal, RequestedReasonCode = c.RequestAudit.Reason.Value, RequestedCorrelationId = c.RequestAudit.CorrelationId,
        };
        CopyDecision(c, row);
        return row;
    }

    public static void CopyDecision(StateCorrection c, StateCorrectionRow r)
    {
        r.Status = c.Decision.Status.ToString();
        r.DecidedAt = c.Decision.DecidedAt;
        r.DecidedBy = c.Decision.DecidedBy?.Value;
        r.DecidedTerminal = c.DecisionAudit?.Terminal;
        r.DecidedReasonCode = c.DecisionAudit?.Reason.Value;
        r.DecidedCorrelationId = c.DecisionAudit?.CorrelationId;
    }

    public static StateCorrection ToDomain(StateCorrectionRow r) => StateCorrection.Restore(
        r.Id, new TenantId(r.TenantId), r.MachineId, r.NewLastReadAt, new SlotMeters(r.CoinIn, r.CoinOut, r.Jackpot, r.GamesPlayed, r.CashDrop), r.SupersedesReadings, r.Note, r.Reference,
        new AuditContext(new UserId(r.RequestedBy), r.RequestedTerminal, ReasonCode.Of(r.RequestedReasonCode), r.RequestedCorrelationId), r.RequestedAt,
        new MachineSnapshot(
            r.PrevLastReadAt, r.PrevLastReadAt is null ? null : new SlotMeters(r.PrevCoinIn ?? 0, r.PrevCoinOut ?? 0, r.PrevJackpot ?? 0, r.PrevGamesPlayed ?? 0, r.PrevCashDrop ?? 0), (uint)r.MachineVersion),
        FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
        r.DecidedBy is null ? null : new AuditContext(new UserId(r.DecidedBy.Value), r.DecidedTerminal!, ReasonCode.Of(r.DecidedReasonCode!), r.DecidedCorrelationId!.Value));

    public static AlertRow ToRow(MeterAlert a) => new()
    {
        Id = a.Id, TenantId = a.TenantId.Value, MachineId = a.MachineId, Kind = a.Kind.ToString(), Detail = a.Detail, RaisedAt = a.RaisedAt,
        AcknowledgedAt = a.AcknowledgedAt, AcknowledgedBy = a.AcknowledgedBy?.Value,
    };

    public static MeterAlert ToDomain(AlertRow r) => MeterAlert.Restore(
        r.Id, new TenantId(r.TenantId), r.MachineId, Enum.Parse<AlertKind>(r.Kind), r.Detail, r.RaisedAt, r.AcknowledgedAt,
        r.AcknowledgedBy is { } by ? new UserId(by) : null);
}

internal sealed class SlotMachineRepository(SlotDbContext db) : ISlotMachineRepository
{
    private readonly Dictionary<Guid, SlotMachineRow> _tracked = [];

    public Task<SlotMachine?> Get(TenantId tenantId, Guid machineId, CancellationToken ct) =>
        Load(m => m.TenantId == tenantId.Value && m.Id == machineId, ct);

    public Task<SlotMachine?> GetByAsset(TenantId tenantId, string assetNumber, CancellationToken ct)
    {
        var asset = assetNumber.Trim().ToUpperInvariant();
        return Load(m => m.TenantId == tenantId.Value && m.AssetNumber == asset, ct);
    }

    public async Task<IReadOnlyList<SlotMachine>> GetMany(TenantId tenantId, IReadOnlyCollection<Guid> machineIds, CancellationToken ct) =>
        machineIds.Count == 0
            ? []
            : (await db.Machines.AsNoTracking().Where(m => m.TenantId == tenantId.Value && machineIds.Contains(m.Id)).ToListAsync(ct)).Select(SlotMapping.ToDomain).ToList();

    public Task<bool> AssetExists(TenantId tenantId, string assetNumber, CancellationToken ct) =>
        db.Machines.AnyAsync(m => m.TenantId == tenantId.Value && m.AssetNumber == assetNumber, ct);

    public async Task<IReadOnlyList<SlotMachine>> List(TenantId tenantId, int skip, int take, CancellationToken ct) =>
        (await db.Machines.AsNoTracking().Where(m => m.TenantId == tenantId.Value).OrderBy(m => m.AssetNumber).Skip(skip).Take(take).ToListAsync(ct))
        .Select(SlotMapping.ToDomain).ToList();

    public void Add(SlotMachine machine)
    {
        var row = SlotMapping.ToRow(machine);
        db.Machines.Add(row);
        _tracked[machine.Id] = row;
    }

    public void Update(SlotMachine machine)
    {
        if (_tracked.TryGetValue(machine.Id, out var row))
        {
            SlotMapping.CopyLastState(machine, row);
        }
    }

    private async Task<SlotMachine?> Load(System.Linq.Expressions.Expression<Func<SlotMachineRow, bool>> filter, CancellationToken ct)
    {
        var row = await db.Machines.SingleOrDefaultAsync(filter, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return SlotMapping.ToDomain(row);
    }
}

internal sealed class MeterLedger(SlotDbContext db) : IMeterLedger
{
    public async Task<RecordedReading?> FindByReference(TenantId tenantId, string reference, CancellationToken ct)
    {
        var row = await db.Readings.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Reference == reference, ct);
        return row is null ? null : SlotMapping.ToDomain(row);
    }

    public void Add(TenantId tenantId, RecordedReading reading) => db.Readings.Add(SlotMapping.ToRow(tenantId, reading));

    public async Task<IReadOnlyList<MachineSum>> SumReadingDeltas(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, Guid? machineId, CancellationToken ct) =>
        (await db.Readings.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.ReadAt >= from && r.ReadAt < to && (machineId == null || r.MachineId == machineId))
            .GroupBy(r => r.MachineId)
            .Select(g => new
            {
                MachineId = g.Key,
                CoinIn = g.Sum(r => r.DeltaCoinIn), CoinOut = g.Sum(r => r.DeltaCoinOut), Jackpot = g.Sum(r => r.DeltaJackpot),
                Games = g.Sum(r => r.DeltaGamesPlayed), Drop = g.Sum(r => r.DeltaCashDrop),
            })
            .ToListAsync(ct))
        .Select(x => new MachineSum(x.MachineId, new SlotMeters(x.CoinIn, x.CoinOut, x.Jackpot, x.Games, x.Drop))).ToList();

    public async Task<IReadOnlyList<RecordedReading>> Latest(TenantId tenantId, Guid machineId, int take, CancellationToken ct) =>
        (await db.Readings.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.MachineId == machineId)
            .OrderByDescending(r => r.ReadAt).Take(take).ToListAsync(ct)).Select(SlotMapping.ToDomain).ToList();

    public async Task<MeterAdjustment?> FindAdjustment(TenantId tenantId, string reference, CancellationToken ct)
    {
        var row = await db.Adjustments.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Reference == reference, ct);
        return row is null ? null : SlotMapping.ToDomain(row);
    }

    public void Add(MeterAdjustment adjustment) => db.Adjustments.Add(SlotMapping.ToRow(adjustment));

    public async Task<IReadOnlyList<MachineDaySum>> SumAdjustments(TenantId tenantId, DateOnly from, DateOnly to, Guid? machineId, CancellationToken ct) =>
        (await db.Adjustments.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.BusinessDate >= from && r.BusinessDate <= to && (machineId == null || r.MachineId == machineId))
            .GroupBy(r => new { r.MachineId, r.BusinessDate })
            .Select(g => new
            {
                g.Key.MachineId, g.Key.BusinessDate,
                CoinIn = g.Sum(r => r.DeltaCoinIn), CoinOut = g.Sum(r => r.DeltaCoinOut), Jackpot = g.Sum(r => r.DeltaJackpot),
                Games = g.Sum(r => r.DeltaGamesPlayed), Drop = g.Sum(r => r.DeltaCashDrop),
            })
            .ToListAsync(ct))
        .Select(x => new MachineDaySum(x.MachineId, x.BusinessDate, new SlotMeters(x.CoinIn, x.CoinOut, x.Jackpot, x.Games, x.Drop))).ToList();
}

internal sealed class IncidentRepository(SlotDbContext db) : IIncidentRepository
{
    private readonly Dictionary<Guid, IncidentRow> _tracked = [];

    public async Task<MachineIncident?> Get(TenantId tenantId, Guid incidentId, CancellationToken ct)
    {
        var row = await db.Incidents.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == incidentId, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return SlotMapping.ToDomain(row);
    }

    public async Task<MachineIncident?> FindByReference(TenantId tenantId, string reference, CancellationToken ct)
    {
        var row = await db.Incidents.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Reference == reference, ct);
        return row is null ? null : SlotMapping.ToDomain(row);
    }

    public async Task<IReadOnlyList<MachineIncident>> List(TenantId tenantId, Guid? machineId, bool openOnly, int take, CancellationToken ct) =>
        (await db.Incidents.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && (machineId == null || r.MachineId == machineId) && (!openOnly || r.ClosedAt == null))
            .OrderByDescending(r => r.OpenedAt).Take(take).ToListAsync(ct)).Select(SlotMapping.ToDomain).ToList();

    public void Add(MachineIncident incident)
    {
        var row = SlotMapping.ToRow(incident);
        db.Incidents.Add(row);
        _tracked[incident.Id] = row;
    }

    public void Update(MachineIncident incident)
    {
        if (_tracked.TryGetValue(incident.Id, out var row))
        {
            SlotMapping.CopyClosure(incident, row);
        }
    }
}

internal sealed class StateCorrectionRepository(SlotDbContext db) : IStateCorrectionRepository
{
    private readonly Dictionary<Guid, StateCorrectionRow> _tracked = [];

    public async Task<StateCorrection?> Get(TenantId tenantId, Guid correctionId, CancellationToken ct)
    {
        var row = await db.StateCorrections.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == correctionId, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return SlotMapping.ToDomain(row);
    }

    public async Task<StateCorrection?> FindByReference(TenantId tenantId, string reference, CancellationToken ct)
    {
        var row = await db.StateCorrections.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Reference == reference, ct);
        return row is null ? null : SlotMapping.ToDomain(row);
    }

    public async Task<IReadOnlyList<StateCorrection>> ListPending(TenantId tenantId, DateTimeOffset now, int take, CancellationToken ct) =>
        (await db.StateCorrections.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.Status == "Pending" && r.ExpiresAt >= now)
            .OrderBy(r => r.RequestedAt).Take(take).ToListAsync(ct)).Select(SlotMapping.ToDomain).ToList();

    public void Add(StateCorrection correction)
    {
        var row = SlotMapping.ToRow(correction);
        db.StateCorrections.Add(row);
        _tracked[correction.Id] = row;
    }

    public void Update(StateCorrection correction)
    {
        if (_tracked.TryGetValue(correction.Id, out var row))
        {
            SlotMapping.CopyDecision(correction, row);
        }
    }
}

internal sealed class AlertRepository(SlotDbContext db) : IAlertRepository
{
    private readonly Dictionary<Guid, AlertRow> _tracked = [];

    public async Task<MeterAlert?> Get(TenantId tenantId, Guid alertId, CancellationToken ct)
    {
        var row = await db.Alerts.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == alertId, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return SlotMapping.ToDomain(row);
    }

    public Task<bool> ExistsOpen(TenantId tenantId, Guid machineId, AlertKind kind, CancellationToken ct)
    {
        var kindName = kind.ToString();
        return db.Alerts.AnyAsync(r => r.TenantId == tenantId.Value && r.MachineId == machineId && r.Kind == kindName && r.AcknowledgedAt == null, ct);
    }

    public async Task<IReadOnlyList<MeterAlert>> List(TenantId tenantId, bool openOnly, int take, CancellationToken ct) =>
        (await db.Alerts.AsNoTracking().Where(r => r.TenantId == tenantId.Value && (!openOnly || r.AcknowledgedAt == null))
            .OrderByDescending(r => r.RaisedAt).Take(take).ToListAsync(ct)).Select(SlotMapping.ToDomain).ToList();

    public void Add(MeterAlert alert)
    {
        var row = SlotMapping.ToRow(alert);
        db.Alerts.Add(row);
        _tracked[alert.Id] = row;
    }

    public void Update(MeterAlert alert)
    {
        if (_tracked.TryGetValue(alert.Id, out var row))
        {
            row.AcknowledgedAt = alert.AcknowledgedAt;
            row.AcknowledgedBy = alert.AcknowledgedBy?.Value;
        }
    }
}

internal sealed class SlotOutbox(SlotDbContext db, IntegrationEventSerializer serializer) : ISlotOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(integrationEvent));
}

internal sealed class SlotUnitOfWork(SlotDbContext db) : ISlotUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Makine veya kayıt aynı anda başka bir işlemle değiştirildi.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı referans veya varlık numarası aynı anda kaydedildi.", e);
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<SlotDbContext>
{
    public SlotDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SlotDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", SlotDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
