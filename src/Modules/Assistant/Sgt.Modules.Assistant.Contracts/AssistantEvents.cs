using Sgt.BuildingBlocks;

namespace Sgt.Modules.Assistant.Contracts;

/// <summary>
/// Asistan bir araç çağırdı (Spec 048 KK8). Outcome: Succeeded, Denied (kullanıcının yetkisi yok), Rejected (beyaz listede olmayan araç) veya Failed.
/// Serbest metin ve kişisel veri taşımaz; yalnız araç adı ve sonuç. Denetim özeti "asistan aracılığıyla" ile başlar.
/// </summary>
public sealed record AssistantToolCalledV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    string Tool,
    string Outcome) : IAuditableEvent
{
    public string Summary => $"Asistan aracılığıyla: araç {Tool} → {Outcome}";
}

/// <summary>Asistanın işlem önerisi değişti (Spec 049 KK5). Kind: Proposed, Confirmed, Cancelled, Failed.</summary>
public sealed record AssistantActionChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid ProposalId,
    string ActionKind,
    string Kind) : IAuditableEvent
{
    public string Summary => $"Asistan aracılığıyla: öneri {ActionKind} {Kind}";
}

/// <summary>
/// Konaklama talebi açıldı veya karara bağlandı (Spec 050 KK4). Kind: Requested, Approved, Rejected. ViaAssistant: talep asistan önerisinden mi geldi.
/// Kişisel veri taşımaz (oyuncu kimliği ve tarih aralığı).
/// </summary>
public sealed record StayRequestChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid StayRequestId,
    Guid PlayerId,
    string Kind,
    bool ViaAssistant) : IAuditableEvent
{
    public string Summary => $"{(ViaAssistant ? "Asistan aracılığıyla: " : string.Empty)}Konaklama talebi {Kind}";
}

/// <summary>
/// Müdür konaklama talebini onayladı (Spec 050 KK4). Hotel modülü (S Vista) bunu tüketecek; henüz tüketici yoktur.
/// EventId talep kimliğinden türetilir, yani bir talep için tek olay vardır.
/// </summary>
public sealed record StayRequestApprovedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    Guid StayRequestId,
    Guid PlayerId,
    DateOnly CheckIn,
    DateOnly CheckOut,
    int Guests) : IIntegrationEvent;

/// <summary>
/// Belge imha / maskeleme işi çalıştı (Spec 054 KK3, ADR-0010): karar verilmiş konaklama taleplerinin notu ve süresi dolan araç çağrısı özetleri maskelendi.
/// Kişisel veri taşımaz (yalnız sayılar).
/// </summary>
public sealed record AssistantRetentionRunV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    int StayNotesMasked,
    int ToolCallsMasked) : IAuditableEvent
{
    public string Summary => $"Asistan saklama işi: {StayNotesMasked} konaklama notu, {ToolCallsMasked} araç çağrısı maskelendi";
}
