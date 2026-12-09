using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Contracts;

/// <summary>Varış/ayrılış satırı (Spec 070). Kişisel veri yok: rezervasyon numarası (kimliğin ilk 8 hanesi), oda tipi kodu, oda numarası.</summary>
public sealed record HotelMovementRow(DateOnly Date, string ReservationNo, string RoomType, string? RoomNumber, string Status, int Nights, int Adults, string Source);

/// <summary>Günlük doluluk: Rooms güncel satılabilir (etkin, OutOfOrder olmayan) oda sayısı; Occupied o gece konaklayan oda sayısı.</summary>
public sealed record HotelOccupancyRow(DateOnly Date, int Rooms, int Occupied);

/// <summary>Günlük gelir (iş günü, tür, para birimi): Gross brüt (düzeltmeler düşülmüş), Tax içindeki vergi. Aktarım/ödeme kalemleri dahil değildir.</summary>
public sealed record HotelRevenueRow(DateOnly Date, string Kind, string Currency, decimal Gross, decimal Tax);

public sealed record HotelDayEndRow(DateOnly BusinessDate, int StaysProcessed, int NightsPosted, int NoShows, DateTimeOffset ClosedAt);

/// <summary>Pickup satırı (Spec 083): rezervasyonun oluşturulduğu iş günü ve para birimi bazında rezervasyon sayısı, oda geceleri ve rezerve oda geliri (TotalAmount). İptal/red hariç.</summary>
public sealed record HotelPickupRow(DateOnly BookingDate, string Currency, int Reservations, int RoomNights, decimal Revenue);

/// <summary>Otel raporları için salt-okuma sorguları (Spec 070). Her çağrı tenant kapsamlıdır ve aralık başına sabit sayıda sorgu yapar.</summary>
public interface IHotelReportQuery
{
    /// <summary>Giriş günü aralıkta olan, iptal/red olmayan rezervasyonlar.</summary>
    Task<IReadOnlyList<HotelMovementRow>> Arrivals(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Çıkış günü (gerçekleşen çıkışlarda gerçek gün) aralıkta olan Giriş yapmış/Çıkış yapmış konaklamalar.</summary>
    Task<IReadOnlyList<HotelMovementRow>> Departures(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);

    Task<IReadOnlyList<HotelOccupancyRow>> Occupancy(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);

    Task<IReadOnlyList<HotelRevenueRow>> Revenue(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Oluşturma günü (iş günü takvimi) aralıkta olan, iptal/red olmayan rezervasyonların pickup özeti.</summary>
    Task<IReadOnlyList<HotelPickupRow>> Pickup(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);

    Task<IReadOnlyList<HotelDayEndRow>> DayEnds(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);
}
