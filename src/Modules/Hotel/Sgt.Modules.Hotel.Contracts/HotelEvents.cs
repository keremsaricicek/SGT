using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Contracts;

/// <summary>
/// Otel tanımı/kat hizmetleri/hizmet rezervasyonu adımı (Spec 041, 043). Denetime düşer. Subject: RoomType, Room, Guest, Settings, Housekeeping, Maintenance, ServiceResource, ServiceBooking.
/// Detail kişisel veri içermez (misafir yalnız kimlikle anılır).
/// </summary>
public sealed record HotelChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    string Subject,
    Guid SubjectId,
    string Change,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Otel {Subject} {SubjectId}: {Change} {Detail}".TrimEnd();
}

/// <summary>
/// Rezervasyon/konaklama adımı (Spec 041, 044). Change: Created, Requested, Approved, Rejected, GuestAssigned, Cancelled, NoShow, CheckedIn, CheckedOut.
/// PlayerId bağlı casino oyuncusudur (kişisel veri değil, kimlik).
/// </summary>
public sealed record HotelReservationChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid ReservationId,
    string Change,
    string Status,
    string Source,
    Guid? PlayerId,
    Guid? GuestId,
    DateOnly Arrival,
    DateOnly Departure,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Rezervasyon {ReservationId}: {Change} {Detail}".TrimEnd();
}
