using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Personel ödemesi (bordro net / avans) Finance'te kaydedildi veya karara bağlandı (denetim 2026-12-05). Denetime düşer.
/// Change: Pending (ödeme bekliyor), Applied (Method Cash: çekmeceden çıktı, ShiftId dolu; Bank: banka ödemesi işaretlendi), Rejected (ErrorCode dolu).
/// Kind: Payroll | Advance. Kişi bilgisi yoktur.
/// </summary>
public sealed record StaffPayoutChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid PayoutId,
    string Kind,
    Guid SourceId,
    string Change,
    string Currency,
    decimal Amount,
    string? Method,
    Guid? ShiftId,
    string? ErrorCode) : IAuditableEvent
{
    public string Summary => $"Personel ödemesi {Kind} {PayoutId}: {Change}";
}
