using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Machines;

public sealed record ListMachinesQuery(TenantId TenantId, int Skip = 0, int Take = 100);

public sealed record MachineSummary(
    Guid MachineId, string AssetNumber, string Location, string Brand, string Model, decimal Denomination, string Currency,
    decimal TheoreticalHoldPercent, DateTimeOffset? LastReadAt, SlotMeters? LastMeters);

/// <summary>Envanter listesi (varlık numarasına göre, sayfalı; sayfa en çok 200).</summary>
public sealed class ListMachinesHandler(ISlotMachineRepository machines) : IQueryHandler<ListMachinesQuery, IReadOnlyList<MachineSummary>>
{
    public const int MaxPage = 200;

    public async Task<IReadOnlyList<MachineSummary>> Handle(ListMachinesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = await machines.List(query.TenantId, Math.Max(0, query.Skip), Math.Clamp(query.Take, 1, MaxPage), ct);
        return page.Select(Summary).ToList();
    }

    internal static MachineSummary Summary(SlotMachine m) => new(
        m.Id, m.AssetNumber, m.Location, m.Brand, m.Model, m.Denomination, m.Currency, m.TheoreticalHoldPercent, m.LastReadAt, m.LastMeters);
}

public sealed record GetMachineQuery(TenantId TenantId, Guid MachineId);

public sealed record ReadingView(
    DateTimeOffset ReadAt, string Method, SlotMeters Meters, SlotMeters Delta, decimal DeltaWin, bool IsReset, string? Note, string Reference);

public sealed record MachineDetail(MachineSummary Machine, IReadOnlyList<ReadingView> Readings);

/// <summary>Makine kartı: tanım, son durum ve son 50 okuma ile farkları.</summary>
public sealed class GetMachineHandler(ISlotMachineRepository machines, IMeterLedger ledger) : IQueryHandler<GetMachineQuery, MachineDetail?>
{
    private const int RecentReadings = 50;

    public async Task<MachineDetail?> Handle(GetMachineQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var machine = await machines.Get(query.TenantId, query.MachineId, ct);
        if (machine is null)
        {
            return null;
        }

        var readings = await ledger.Latest(query.TenantId, machine.Id, RecentReadings, ct);
        return new MachineDetail(
            ListMachinesHandler.Summary(machine),
            readings.Select(r => new ReadingView(
                r.Reading.ReadAt, r.Reading.Method.ToString(), r.Reading.Meters, r.Delta, r.Delta.MachineWin, r.Reading.IsReset, r.Reading.Note, r.Reading.Reference)).ToList());
    }
}
