using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Devices;

/// <summary>
/// Kişisel cihaz kuralı (kararlar 9b, Spec 027 KK2): işlem yalnız kayıtlı, etkin ve doğru cihaz sırrını (X-Terminal-Key) sunan
/// casino cihazından yapılır. Terminal adı serbest metindir ve taklit edilebilir; kimlik kanıtı sırdır.
/// (Kiracı, terminal, kullanıcı) başına art arda N hatalı denemeden sonra o kullanıcıya geçici kilit (DeviceFailureTracker, DeviceLocked denetimi);
/// doğru sır kilitliyken de kabul edilir, böylece başkasının yanlış denemeleri gerçek cihazı engelleyemez.
/// Başarısız deneme sır olmadan (yalnız terminal adı) denetime yazılır. Masa/slot dışı komutlar da bu kapıyı kullanmalıdır.
/// </summary>
public sealed class DeviceGate(ITerminalRepository terminals, IFloorEvents events, IFloorUnitOfWork unitOfWork, IClock clock, DeviceFailureTracker tracker)
{
    public async Task<Result> Ensure(TenantId tenantId, AuditContext audit, string? deviceKey, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var terminal = await terminals.FindActive(tenantId, audit.Terminal, ct);
        var key = new DeviceFailureKey(tenantId, CasinoTerminal.Normalize(audit.Terminal), audit.Actor);
        var now = clock.UtcNow;
        if (terminal is not null && terminal.AcceptsKey(deviceKey))
        {
            tracker.Reset(key);
            return Result.Success();
        }

        if (terminal is not null && tracker.IsLocked(key, now))
        {
            // Bu kullanıcı kilitli: yanlış sır geri çevrilir, tekrar denetim yazılmaz (kilit olayı zaten yazıldı).
            return FloorErrors.DeviceLocked;
        }

        var reason = terminal is null ? "kayıtsız cihaz" : string.IsNullOrEmpty(deviceKey) ? "cihaz sırrı yok" : "cihaz sırrı hatalı";
        events.Publish(tenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DeviceRejected, $"{audit.Terminal} ({reason})", audit, now));
        if (terminal is not null && tracker.RecordFailure(key, now))
        {
            events.Publish(tenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DeviceLocked, $"{audit.Terminal} (kullanıcı {audit.Actor.Value:N}: art arda hatalı deneme, geçici kilit)", audit, now));
        }

        await unitOfWork.Commit(ct);
        return FloorErrors.DeviceNotRegistered;
    }
}
