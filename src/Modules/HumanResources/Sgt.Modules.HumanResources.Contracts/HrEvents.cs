using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Contracts;

/// <summary>
/// İK'da personel adımı oldu (Spec 037 KK10, Spec 040 KK6). Denetime düşer. Özet kişisel veri içermez; yalnız personel numarası.
/// Change: EmployeeHired, EmployeeUpdated, EmployeeTerminated, ContractDefined, DocumentUploaded, DocumentDownloaded, DocumentArchived,
/// CredentialRecorded, PlayerLinked, BackgroundCheckRecorded, PerformanceRecorded, DisciplineRecorded, CandidateAdded, CandidateStageChanged,
/// BlacklistAdded, BlacklistRemoved.
/// </summary>
public sealed record StaffChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid SubjectId,
    string EmployeeNumber,
    string Change,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Personel {EmployeeNumber}: {Change} {Detail}".TrimEnd();
}

/// <summary>
/// Süreli belge bitmek üzere (Spec 037 KK8). EventId (tenant, belge, eşik)ten deterministiktir. ThresholdDays: ulaşılan eşik (0 = doldu).
/// Kişisel veri taşımaz: yalnız personel numarası, tür ve etiket.
/// </summary>
public sealed record StaffCredentialExpiringV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    Guid EmployeeId,
    string EmployeeNumber,
    Guid CredentialId,
    string Kind,
    string Label,
    DateOnly ExpiresOn,
    int DaysLeft,
    int ThresholdDays) : IIntegrationEvent;
