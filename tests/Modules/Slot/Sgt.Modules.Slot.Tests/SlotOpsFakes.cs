using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Slot.Application.Integration;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Tests;

internal sealed class FakeHandpays : IHandpayRepository
{
    public List<Handpay> Items { get; } = [];

    public Task<Handpay?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(h => h.TenantId == tenantId && h.Id == id));

    public Task<IReadOnlyList<Handpay>> List(TenantId tenantId, HandpayStatus? status, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Handpay>>(Items.Where(h => h.TenantId == tenantId && (status is null || h.Status == status)).Take(take).ToList());

    public void Add(Handpay handpay) => Items.Add(handpay);

    public void Update(Handpay handpay)
    {
    }
}

internal sealed class FakeDrops : IDropCountRepository
{
    public List<SlotDropCount> Counts { get; } = [];

    public List<DropCountReversal> Reversals { get; } = [];

    public Task<SlotDropCount?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Counts.FirstOrDefault(c => c.TenantId == tenantId && c.Id == id));

    public Task<decimal?> LatestValidMeterDrop(TenantId tenantId, Guid machineId, CancellationToken ct) =>
        Task.FromResult(Counts.Where(c => c.TenantId == tenantId && c.MachineId == machineId
            && !Reversals.Any(r => r.CountId == c.Id && r.Decision.Status == DecisionStatus.Approved)).OrderByDescending(c => c.CountedAt).Select(c => (decimal?)c.MeterDrop).FirstOrDefault());

    public Task<IReadOnlyList<DropCountEntry>> List(TenantId tenantId, Guid? machineId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DropCountEntry>>(Counts.Where(c => c.TenantId == tenantId && (machineId is null || c.MachineId == machineId))
            .Select(c => new DropCountEntry(c, Reversals.Any(r => r.CountId == c.Id && r.Decision.Status == DecisionStatus.Approved))).Take(take).ToList());

    public void Add(SlotDropCount count) => Counts.Add(count);

    public Task<DropCountReversal?> GetReversal(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Reversals.FirstOrDefault(r => r.TenantId == tenantId && r.Id == id));

    public Task<bool> HasActiveReversal(TenantId tenantId, Guid countId, CancellationToken ct) =>
        Task.FromResult(Reversals.Any(r => r.CountId == countId && r.Decision.Status != DecisionStatus.Rejected));

    public Task<IReadOnlyList<DropCountReversal>> ListPendingReversals(TenantId tenantId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DropCountReversal>>(Reversals.Where(r => r.Decision.IsPending).Take(take).ToList());

    public void AddReversal(DropCountReversal reversal) => Reversals.Add(reversal);

    public void UpdateReversal(DropCountReversal reversal)
    {
    }
}

internal sealed class FakeSessions : ISlotSessionRepository
{
    public List<SlotSession> Items { get; } = [];

    public Task<SlotSession?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(s => s.TenantId == tenantId && s.Id == id));

    public Task<bool> MachineHasOpen(TenantId tenantId, Guid machineId, CancellationToken ct) => Task.FromResult(Items.Any(s => s.MachineId == machineId && s.IsOpen));

    public Task<bool> PlayerHasOpen(TenantId tenantId, Guid playerId, CancellationToken ct) => Task.FromResult(Items.Any(s => s.PlayerId == playerId && s.IsOpen));

    public Task<IReadOnlyList<SlotSession>> List(TenantId tenantId, bool openOnly, Guid? playerId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SlotSession>>(Items.Where(s => (!openOnly || s.IsOpen) && (playerId is null || s.PlayerId == playerId)).Take(take).ToList());

    public void Add(SlotSession session) => Items.Add(session);

    public void Update(SlotSession session)
    {
    }
}

internal sealed class FakeVendorMaps : IVendorMapRepository
{
    public Dictionary<string, VendorMachineMap> Items { get; } = [];

    public Task<VendorMachineMap?> Get(TenantId tenantId, string source, string vendorMachineId, CancellationToken ct) =>
        Task.FromResult(Items.GetValueOrDefault($"{source}|{vendorMachineId}"));

    public Task<IReadOnlyList<VendorMachineMap>> List(TenantId tenantId, string source, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VendorMachineMap>>(Items.Values.Where(m => m.Source == source).Take(take).ToList());

    public void Upsert(VendorMachineMap map, bool exists) => Items[$"{map.Source}|{map.VendorMachineId}"] = map;
}

internal sealed class FakeIngestLog : ISourceIngestLog
{
    public HashSet<string> Items { get; } = [];

    public Task<bool> Exists(TenantId tenantId, string source, string reference, CancellationToken ct) => Task.FromResult(Items.Contains($"{source}|{reference}"));

    public void Add(TenantId tenantId, string source, string reference, DateTimeOffset at) => Items.Add($"{source}|{reference}");
}

internal sealed class FakeInbox : ISlotInbox
{
    private readonly HashSet<(Guid, string)> _done = [];

    public Task<bool> AlreadyProcessed(Guid eventId, string handler, CancellationToken ct) => Task.FromResult(_done.Contains((eventId, handler)));

    public void MarkProcessed(Guid eventId, string handler) => _done.Add((eventId, handler));
}

internal sealed class FakePlayers : IPlayerStatusQuery
{
    public Dictionary<Guid, bool> Restricted { get; } = [];

    public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        Task.FromResult(Restricted.TryGetValue(playerId, out var restricted) ? new PlayerStatusDto(playerId, "P1", restricted) : null);
}

/// <summary>Sabit okuma listesi döndüren sahte kaynak (gerçek protokol olmadan akış testi).</summary>
internal sealed class FakeSource(params SourceReading[] readings) : ISlotDataSource, ISlotDataSourceFactory
{
    public string Source => "Nexio";

    public Task<Result<SourceReadResult>> Read(CancellationToken ct) => Task.FromResult<Result<SourceReadResult>>(new SourceReadResult(readings, 0));

    public Result<ISlotDataSource> FromContent(string source, string content) => source == "Nexio" ? this : SlotErrors.UnknownSource;
}
