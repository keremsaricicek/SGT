using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Devices;

/// <summary>
/// Kişisel cihaz kuralı (kararlar 9b, Spec 027 KK2): işlem yalnız kayıtlı, etkin ve doğru cihaz sırrını (X-Terminal-Key) sunan
/// casino cihazından yapılır. Terminal adı serbest metindir ve taklit edilebilir; kimlik kanıtı sırdır.
/// Terminal başına art arda N hatalı denemeden sonra geçici kilit (DeviceFailureTracker, DeviceLocked denetimi).
/// Başarısız deneme sır olmadan (yalnız terminal adı) denetime yazılır. Masa/slot dışı komutlar da bu kapıyı kullanmalıdır.
/// </summary>
public sealed class DeviceGate(ITerminalRepository terminals, IFloorEvents events, IFloorUnitOfWork unitOfWork, IClock clock, DeviceFailureTracker tracker)
{
    public async Task<Result> Ensure(TenantId tenantId, AuditContext audit, string? deviceKey, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var terminal = await terminals.FindActive(tenantId, audit.Terminal, ct);
        var key = (tenantId, CasinoTerminal.Normalize(audit.Terminal));
        var now = clock.UtcNow;
        if (terminal is not null && tracker.IsLocked(key, now))
        {
            // Kilitliyken doğru sır da reddedilir; tekrar tekrar denetim yazılmaz (kilit olayı zaten yazıldı).
            return FloorErrors.DeviceLocked;
        }

        if (terminal is not null && terminal.AcceptsKey(deviceKey))
        {
            tracker.Reset(key);
            return Result.Success();
        }

        var reason = terminal is null ? "kayıtsız cihaz" : string.IsNullOrEmpty(deviceKey) ? "cihaz sırrı yok" : "cihaz sırrı hatalı";
        events.Publish(tenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DeviceRejected, $"{audit.Terminal} ({reason})", audit, now));
        if (terminal is not null && tracker.RecordFailure(key, now))
        {
            events.Publish(tenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DeviceLocked, $"{audit.Terminal} (art arda hatalı deneme, geçici kilit)", audit, now));
        }

        await unitOfWork.Commit(ct);
        return FloorErrors.DeviceNotRegistered;
    }
}
