using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Corrections;
using Sgt.Modules.Slot.Application.Meters;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Tests;

internal sealed class FakeMachines : ISlotMachineRepository
{
    private readonly Dictionary<Guid, SlotMachine> _items = [];

    public void Add(SlotMachine machine) => _items[machine.Id] = machine;

    public void Update(SlotMachine machine) => _items[machine.Id] = machine;

    public int GetCalls { get; private set; }

    public Task<IReadOnlyList<SlotMachine>> GetMany(TenantId tenantId, IReadOnlyCollection<Guid> machineIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SlotMachine>>(_items.Values.Where(m => m.TenantId == tenantId && machineIds.Contains(m.Id)).ToList());

    public Task<SlotMachine?> Get(TenantId tenantId, Guid machineId, CancellationToken ct)
    {
        GetCalls++;
        return Task.FromResult(_items.Values.FirstOrDefault(m => m.TenantId == tenantId && m.Id == machineId));
    }

    public Task<SlotMachine?> GetByAsset(TenantId tenantId, string assetNumber, CancellationToken ct) =>
        Task.FromResult(_items.Values.FirstOrDefault(m => m.TenantId == tenantId && string.Equals(m.AssetNumber, assetNumber.Trim(), StringComparison.OrdinalIgnoreCase)));

    public Task<bool> AssetExists(TenantId tenantId, string assetNumber, CancellationToken ct) =>
        Task.FromResult(_items.Values.Any(m => m.TenantId == tenantId && m.AssetNumber == assetNumber));

    public Task<IReadOnlyList<SlotMachine>> List(TenantId tenantId, int skip, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SlotMachine>>(_items.Values.Where(m => m.TenantId == tenantId).OrderBy(m => m.AssetNumber, StringComparer.Ordinal).Skip(skip).Take(take).ToList());
}

internal sealed class FakeLedger : IMeterLedger
{
    public List<(TenantId Tenant, RecordedReading Reading)> Readings { get; } = [];

    public List<MeterAdjustment> Adjustments { get; } = [];

    public Task<RecordedReading?> FindByReference(TenantId tenantId, string reference, CancellationToken ct) =>
        Task.FromResult(Readings.Where(r => r.Tenant == tenantId && r.Reading.Reading.Reference == reference).Select(r => r.Reading).FirstOrDefault());

    public void Add(TenantId tenantId, RecordedReading reading) => Readings.Add((tenantId, reading));

    public Task<IReadOnlyList<MachineSum>> SumReadingDeltas(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, Guid? machineId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MachineSum>>(Readings
            .Where(r => r.Tenant == tenantId && r.Reading.Reading.ReadAt >= from && r.Reading.Reading.ReadAt < to && (machineId is null || r.Reading.MachineId == machineId))
            .GroupBy(r => r.Reading.MachineId)
            .Select(g => new MachineSum(g.Key, g.Aggregate(SlotMeters.Zero, (s, r) => s.Plus(r.Reading.Delta)))).ToList());

    public Task<IReadOnlyList<RecordedReading>> Latest(TenantId tenantId, Guid machineId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<RecordedReading>>(Readings.Where(r => r.Tenant == tenantId && r.Reading.MachineId == machineId)
            .Select(r => r.Reading).OrderByDescending(r => r.Reading.ReadAt).Take(take).ToList());

    public Task<MeterAdjustment?> FindAdjustment(TenantId tenantId, string reference, CancellationToken ct) =>
        Task.FromResult(Adjustments.FirstOrDefault(a => a.TenantId == tenantId && a.Reference == reference));

    public void Add(MeterAdjustment adjustment) => Adjustments.Add(adjustment);

    public Task<IReadOnlyList<MachineDaySum>> SumAdjustments(TenantId tenantId, DateOnly from, DateOnly to, Guid? machineId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MachineDaySum>>(Adjustments
            .Where(a => a.TenantId == tenantId && a.BusinessDate >= from && a.BusinessDate <= to && (machineId is null || a.MachineId == machineId))
            .GroupBy(a => (a.MachineId, a.BusinessDate))
            .Select(g => new MachineDaySum(g.Key.MachineId, g.Key.BusinessDate, g.Aggregate(SlotMeters.Zero, (s, a) => s.Plus(a.Delta)))).ToList());
}

internal sealed class FakeAlerts : IAlertRepository
{
    public List<MeterAlert> Items { get; } = [];

    public Task<MeterAlert?> Get(TenantId tenantId, Guid alertId, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(a => a.TenantId == tenantId && a.Id == alertId));

    public Task<bool> ExistsOpen(TenantId tenantId, Guid machineId, AlertKind kind, CancellationToken ct) =>
        Task.FromResult(Items.Any(a => a.TenantId == tenantId && a.MachineId == machineId && a.Kind == kind && a.IsOpen));

    public Task<IReadOnlyList<MeterAlert>> List(TenantId tenantId, bool openOnly, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MeterAlert>>(Items.Where(a => a.TenantId == tenantId && (!openOnly || a.IsOpen)).Take(take).ToList());

    public void Add(MeterAlert alert) => Items.Add(alert);

    public void Update(MeterAlert alert)
    {
    }
}

internal sealed class FakeIncidents : IIncidentRepository
{
    public List<MachineIncident> Items { get; } = [];

    public Task<MachineIncident?> Get(TenantId tenantId, Guid incidentId, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(i => i.TenantId == tenantId && i.Id == incidentId));

    public Task<MachineIncident?> FindByReference(TenantId tenantId, string reference, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(i => i.TenantId == tenantId && i.Reference == reference));

    public Task<IReadOnlyList<MachineIncident>> List(TenantId tenantId, Guid? machineId, bool openOnly, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MachineIncident>>(Items.Where(i => i.TenantId == tenantId && (machineId is null || i.MachineId == machineId) && (!openOnly || i.IsOpen)).Take(take).ToList());

    public void Add(MachineIncident incident) => Items.Add(incident);

    public void Update(MachineIncident incident)
    {
    }
}

internal sealed class FakeCorrections : IStateCorrectionRepository
{
    public List<StateCorrection> Items { get; } = [];

    public Task<StateCorrection?> Get(TenantId tenantId, Guid correctionId, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(c => c.TenantId == tenantId && c.Id == correctionId));

    public Task<StateCorrection?> FindByReference(TenantId tenantId, string reference, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(c => c.TenantId == tenantId && c.Reference == reference));

    public Task<IReadOnlyList<StateCorrection>> ListPending(TenantId tenantId, DateTimeOffset now, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StateCorrection>>(Items.Where(c => c.TenantId == tenantId && c.Decision.IsPending && !c.IsExpired(now)).Take(take).ToList());

    public void Add(StateCorrection correction) => Items.Add(correction);

    public void Update(StateCorrection correction)
    {
    }
}

internal sealed class FakeOutbox : ISlotOutbox
{
    public List<IIntegrationEvent> Events { get; } = [];

    public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
}

internal sealed class FakeUnitOfWork : ISlotUnitOfWork
{
    public int Commits { get; private set; }

    public Task Commit(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FixedClock : IClock
{
    public DateTimeOffset UtcNow { get; set; }
}

/// <summary>Tüm bağımlılıkları bir araya getirir; handler'lar aynı sahte depoları paylaşır.</summary>
internal sealed class SlotWorld
{
    public static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    public static readonly DateTimeOffset T0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    public SlotWorld()
    {
        Clock = new FixedClock { UtcNow = T0.AddDays(2) };
        Guard = new CorrectionGuard(Ledger, Clock);
        Recorder = new MeterRecorder(Machines, Ledger, new MeterAlertRaiser(Alerts, Uow, Clock), Outbox, Uow);
    }

    public FakeMachines Machines { get; } = new();

    public FakeLedger Ledger { get; } = new();

    public FakeAlerts Alerts { get; } = new();

    public FakeIncidents Incidents { get; } = new();

    public FakeCorrections Corrections { get; } = new();

    public FakeOutbox Outbox { get; } = new();

    public FakeUnitOfWork Uow { get; } = new();

    public FixedClock Clock { get; }

    public MeterRecorder Recorder { get; }

    public CorrectionGuard Guard { get; }

    public static AuditContext Audit() => new(UserId.New(), "SLOT-1", ReasonCode.Of("METERS"), Guid.NewGuid());

    public SlotMachine AddMachine(string asset = "SS-001", decimal theoreticalHold = 90m)
    {
        var machine = SlotMachine.Define(Guid.NewGuid(), Tenant, asset, "Salon A", "Demo Gaming", "M1", 0.01m, "TRY", theoreticalHold).Value;
        Machines.Add(machine);
        return machine;
    }

    public static SlotMeters Meters(decimal coinIn, decimal coinOut, decimal jackpot = 0, long games = 0, decimal drop = 0) => new(coinIn, coinOut, jackpot, games, drop);

    public Task<Result> Record(string asset, DateTimeOffset at, SlotMeters meters, string reference, bool reset = false, string? note = null, ReadingMethod method = ReadingMethod.Manual, bool audit = true) =>
        Recorder.Record(Tenant, new MeterReadingInput(asset, at, meters, method, reference, reset, note), Audit(), new RecordOptions(audit), CancellationToken.None);
}
