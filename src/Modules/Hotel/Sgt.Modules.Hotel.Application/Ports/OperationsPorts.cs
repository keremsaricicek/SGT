using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Ports;

public interface IMaintenanceRepository
{
    Task<MaintenanceRequest?> Get(TenantId tenantId, Guid requestId, CancellationToken ct);

    void Add(MaintenanceRequest request);

    /// <summary>Odada, excludeId dışında, çözülmemiş OutOfOrder talep var mı.</summary>
    Task<bool> HasOtherOpenOutOfOrder(TenantId tenantId, Guid roomId, Guid excludeId, CancellationToken ct);

    /// <summary>En yeniden eskiye imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<MaintenanceRequest>> List(TenantId tenantId, MaintenanceStatus? status, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct);
}

public interface IServiceResourceRepository
{
    Task<ServiceResource?> Get(TenantId tenantId, Guid resourceId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    void Add(ServiceResource resource);

    Task<IReadOnlyList<ServiceResource>> List(TenantId tenantId, CancellationToken ct);
}

public interface IServiceBookingRepository
{
    Task<ServiceBooking?> Get(TenantId tenantId, Guid bookingId, CancellationToken ct);

    void Add(ServiceBooking booking);

    /// <summary>Kaynak başına işlem boyunca süren kilit; çakışma kontrolü ile yazmayı serileştirir. Commit ile bırakılır.</summary>
    Task LockResource(TenantId tenantId, Guid resourceId, CancellationToken ct);

    /// <summary>Aralıkla çakışan Booked/Completed rezervasyon var mı (SQL'de).</summary>
    Task<bool> Overlaps(TenantId tenantId, Guid resourceId, DateTimeOffset start, DateTimeOffset end, Guid? excludeId, CancellationToken ct);

    /// <summary>Başlangıca göre yeniden eskiye imleçli; Take+1 satır döner.</summary>
    Task<IReadOnlyList<ServiceBooking>> List(TenantId tenantId, Guid? resourceId, DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset? beforeStart, Guid? beforeId, int take, CancellationToken ct);
}
