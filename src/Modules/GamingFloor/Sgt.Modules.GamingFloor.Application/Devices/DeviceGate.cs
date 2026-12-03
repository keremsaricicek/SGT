using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Devices;

/// <summary>
/// Kişisel cihaz kuralı (kararlar 9b, Spec 027 KK2): işlem yalnız kayıtlı, etkin ve doğru cihaz sırrını (X-Terminal-Key) sunan
/// casino cihazından yapılır. Terminal adı serbest metindir ve taklit edilebilir; kimlik kanıtı sırdır.
/// Başarısız deneme sır olmadan (yalnız terminal adı) denetime yazılır. Masa/slot dışı komutlar da bu kapıyı kullanmalıdır.
/// </summary>
public sealed class DeviceGate(ITerminalRepository terminals, IFloorEvents events, IFloorUnitOfWork unitOfWork, IClock clock)
{
    public async Task<Result> Ensure(TenantId tenantId, AuditContext audit, string? deviceKey, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var terminal = await terminals.FindActive(tenantId, audit.Terminal, ct);
        if (terminal is not null && terminal.AcceptsKey(deviceKey))
        {
            return Result.Success();
        }

        var reason = terminal is null ? "kayıtsız cihaz" : string.IsNullOrEmpty(deviceKey) ? "cihaz sırrı yok" : "cihaz sırrı hatalı";
        events.Publish(tenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DeviceRejected, $"{audit.Terminal} ({reason})", audit, clock.UtcNow));
        await unitOfWork.Commit(ct);
        return FloorErrors.DeviceNotRegistered;
    }
}
