using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Contracts;

/// <summary>Açık masanın anlık durumu. Kişisel veri taşımaz; Seats masa başına en fazla koltuk sayısıdır.</summary>
public sealed record LiveTableRow(string TableCode, string Currency, int Seats, int Players, decimal ChipsInFront, decimal PlayedAmount);

/// <summary>Açık masaların bir sayfası (masa koduna göre sıralı); Total tüm açık masa sayısıdır.</summary>
public sealed record LiveTablePageResult(int Total, IReadOnlyList<LiveTableRow> Items);

/// <summary>
/// Slot durum özeti. Playing: son <see cref="ILiveFloorQuery.SlotWindow"/> içinde oyun (coin-in) okuması var;
/// Idle: aynı pencerede okuma var ama oyun yok; Offline: pencerede okuma yok ya da hiç okuma gelmedi (hata/kapalı).
/// </summary>
public sealed record LiveSlotCounts(int Total, int Playing, int Idle, int Offline);

/// <summary>Canlı salon anlık okuması (Spec 030). Her sorgu tenant kapsamlıdır.</summary>
public interface ILiveFloorQuery
{
    /// <summary>Bu süredir okuma gelmeyen slot çevrimdışı sayılır.</summary>
    static readonly TimeSpan SlotWindow = TimeSpan.FromMinutes(15);

    /// <summary>Açık masalar; page 1'den, pageSize 1–200.</summary>
    Task<LiveTablePageResult> OpenTables(TenantId tenantId, int page, int pageSize, CancellationToken ct);

    Task<LiveSlotCounts> Slots(TenantId tenantId, CancellationToken ct);
}
