using System.Collections.Concurrent;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;

namespace Sgt.Modules.Hotel.Infrastructure.Adapters;

/// <summary>
/// Benzetim kapı kilidi adaptörü (Spec 071): gerçek cihaz/vendor protokolü bağlanana kadar kullanılır. Kartları bellekte tutar; kişisel veri tutmaz.
/// Vendor entegrasyonu (kart kodlayıcı, kilit yazılımı) bu arayüzün yeni bir uygulaması olarak yazılır; Hotel çekirdeği değişmez.
/// </summary>
internal sealed class SimulatedDoorLockAdapter : IDoorLockAdapter
{
    private static readonly ConcurrentDictionary<string, (Guid Tenant, string Room, DateTimeOffset To, bool Active)> Cards = new();

    public Task<Result<string>> IssueKey(TenantId tenantId, string roomNumber, DateTimeOffset validFrom, DateTimeOffset validTo, CancellationToken ct)
    {
        var reference = $"SIM-{Guid.NewGuid():N}";
        Cards[reference] = (tenantId.Value, roomNumber, validTo, true);
        return Task.FromResult(Result.Success(reference));
    }

    public Task<Result> CancelKey(TenantId tenantId, string vendorRef, CancellationToken ct)
    {
        if (Cards.TryGetValue(vendorRef, out var card) && card.Tenant == tenantId.Value)
        {
            Cards[vendorRef] = card with { Active = false };
        }

        return Task.FromResult(Result.Success());
    }
}
