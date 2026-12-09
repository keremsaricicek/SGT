using Sgt.BuildingBlocks;

namespace Sgt.Modules.Reporting.Contracts;

/// <summary>Hedef/bütçe önerisi yapıldı veya karara bağlandı (Kind: Proposed/Approved/Rejected); denetime düşer (Spec 030 KK11).</summary>
public sealed record PerformanceTargetChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid ProposalId,
    string Kind,
    string Period,
    string TargetKind,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"Hedef {TargetKind} {Period} {Currency} {Amount}: {Kind}";
}

/// <summary>
/// Mobil bildirim sözleşmesi (Spec 030 KK10): AlertKind "WinTargetReached" veya "LossBudgetExceeded". Yayımlayan ve push gönderen servis ayrı iştir;
/// gün/hafta başına (tenant, dönem, tür, para birimi, tarih) tek bildirim için EventId bu birleşimden türetilmelidir.
/// </summary>
public sealed record ManagementAlertRaisedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    string AlertKind,
    string Period,
    string Currency,
    decimal Target,
    decimal Actual) : IIntegrationEvent;

/// <summary>
/// Rapor dışa aktarımı istendi veya indirildi (Kind: Requested/Downloaded); denetime düşer (Spec 047 KK5).
/// Filtre (rapor kodu, tarih aralığı, biçim) bulunur; satır içeriği yoktur.
/// </summary>
public sealed record ReportExportedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid JobId,
    string Kind,
    string ReportCode,
    DateOnly From,
    DateOnly To,
    string Format) : IAuditableEvent
{
    public string Summary => $"Rapor dışa aktarım {Kind}: {ReportCode} {From:yyyy-MM-dd}..{To:yyyy-MM-dd} {Format}";
}

/// <summary>Resmi rapor ayar önerisi yapıldı veya karara bağlandı (Kind: Proposed/Approved/Rejected); denetime düşer (Spec 081 KK5). Eşik ve oran olay içinde taşınır.</summary>
public sealed record OfficialSettingsChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid ProposalId,
    string Kind,
    bool Enabled,
    decimal? TaxPercent,
    IReadOnlyDictionary<string, decimal> Thresholds) : IAuditableEvent
{
    public string Summary => $"Resmi rapor ayarı {Kind}: etkin={Enabled}, vergi %={TaxPercent?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "-"}, eşik={string.Join('/', Thresholds.Select(t => $"{t.Key}:{t.Value:0.##}"))}";
}
