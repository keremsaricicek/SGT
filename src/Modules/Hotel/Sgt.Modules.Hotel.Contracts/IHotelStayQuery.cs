using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Contracts;

/// <summary>Oyuncunun şu anki konaklaması (Spec 044 KK6): oda numarası ve tarihler; kişisel veri yok.</summary>
public sealed record HotelStayDto(Guid ReservationId, string RoomNumber, DateOnly Arrival, DateOnly Departure);

public interface IHotelStayQuery
{
    /// <summary>Oyuncunun (veya bağlı misafirinin) Giriş yapmış konaklaması; yoksa null.</summary>
    Task<HotelStayDto?> CurrentStay(TenantId tenantId, Guid playerId, CancellationToken ct);
}
