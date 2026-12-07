using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Ports;

public sealed record MachineSum(Guid MachineId, SlotMeters Sum);

public sealed record MachineDaySum(Guid MachineId, DateOnly Day, SlotMeters Sum);

public interface ISlotMachineRepository
{
    Task<SlotMachine?> Get(TenantId tenantId, Guid machineId, CancellationToken ct);

    Task<SlotMachine?> GetByAsset(TenantId tenantId, string assetNumber, CancellationToken ct);

    Task<bool> AssetExists(TenantId tenantId, string assetNumber, CancellationToken ct);

    /// <summary>Verilen kimliklerdeki makineler (tek sorgu; listelerde N+1 olmasın diye).</summary>
    Task<IReadOnlyList<SlotMachine>> GetMany(TenantId tenantId, IReadOnlyCollection<Guid> machineIds, CancellationToken ct);

    /// <summary>Varlık numarasına göre sıralı sayfa.</summary>
    Task<IReadOnlyList<SlotMachine>> List(TenantId tenantId, int skip, int take, CancellationToken ct);

    void Add(SlotMachine machine);

    /// <summary>Repository'den okunmuş makinenin son sayaç durumunu kaydeder.</summary>
    void Update(SlotMachine machine);
}

/// <summary>Sayaç okumaları ve düzeltmeleri; ikisi de append-only'dir (DB tetikleyicisi UPDATE/DELETE'i reddeder).</summary>
public interface IMeterLedger
{
    Task<RecordedReading?> FindByReference(TenantId tenantId, string reference, CancellationToken ct);

    void Add(TenantId tenantId, RecordedReading reading);

    /// <summary>[from, to) aralığındaki okuma farklarının makine başına toplamı (veritabanında GROUP BY; satırlar belleğe çekilmez).</summary>
    Task<IReadOnlyList<MachineSum>> SumReadingDeltas(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, Guid? machineId, CancellationToken ct);

    Task<IReadOnlyList<RecordedReading>> Latest(TenantId tenantId, Guid machineId, int take, CancellationToken ct);

    Task<MeterAdjustment?> FindAdjustment(TenantId tenantId, string reference, CancellationToken ct);

    void Add(MeterAdjustment adjustment);

    /// <summary>Düzeltmelerin makine ve iş günü başına toplamı (veritabanında GROUP BY).</summary>
    Task<IReadOnlyList<MachineDaySum>> SumAdjustments(TenantId tenantId, DateOnly from, DateOnly to, Guid? machineId, CancellationToken ct);
}

public interface IIncidentRepository
{
    Task<MachineIncident?> Get(TenantId tenantId, Guid incidentId, CancellationToken ct);

    Task<MachineIncident?> FindByReference(TenantId tenantId, string reference, CancellationToken ct);

    Task<IReadOnlyList<MachineIncident>> List(TenantId tenantId, Guid? machineId, bool openOnly, int take, CancellationToken ct);

    void Add(MachineIncident incident);

    void Update(MachineIncident incident);
}

public interface IAlertRepository
{
    Task<MeterAlert?> Get(TenantId tenantId, Guid alertId, CancellationToken ct);

    /// <summary>Makine ve türde hâlâ açık uyarı var mı (en çok bir açık uyarı; veritabanında kısmi UNIQUE ile de güvence altında).</summary>
    Task<bool> ExistsOpen(TenantId tenantId, Guid machineId, AlertKind kind, CancellationToken ct);

    Task<IReadOnlyList<MeterAlert>> List(TenantId tenantId, bool openOnly, int take, CancellationToken ct);

    void Add(MeterAlert alert);

    void Update(MeterAlert alert);
}

public interface IStateCorrectionRepository
{
    Task<StateCorrection?> Get(TenantId tenantId, Guid correctionId, CancellationToken ct);

    Task<StateCorrection?> FindByReference(TenantId tenantId, string reference, CancellationToken ct);

    /// <summary>Bekleyen ve süresi dolmamış istekler.</summary>
    Task<IReadOnlyList<StateCorrection>> ListPending(TenantId tenantId, DateTimeOffset now, int take, CancellationToken ct);

    void Add(StateCorrection correction);

    void Update(StateCorrection correction);
}

/// <summary>Olayı modülün outbox'ına ekler; unit of work ile aynı transaction'da yazılır.</summary>
public interface ISlotOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

public interface ISlotUnitOfWork : IUnitOfWork
{
}

public interface ISlotInbox : IInbox
{
}
