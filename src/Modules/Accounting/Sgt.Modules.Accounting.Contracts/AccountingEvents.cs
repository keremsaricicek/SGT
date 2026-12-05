using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Contracts;

/// <summary>Yevmiye satırı özeti: hesap, para birimi, işaretli tutar (borç +, alacak −) ve kayıt anı kuru (1 birim = kaç TRY).</summary>
public sealed record AccountingLineDto(string AccountCode, string Currency, decimal Amount, decimal RateTry);

/// <summary>
/// Muhasebede adım oldu (Spec 034 KK10, 035 KK3). Denetime düşer.
/// Change: AccountDefined, AccountDeactivated, JournalPosted, ReversalRequested, ReversalApproved, ReversalRejected,
/// MappingProposed, MappingApproved, MappingRejected, SuspenseRecorded, SuspenseResolved, PeriodClosed.
/// SubjectId: ilgili kayıt (hesap için eşsiz kimlik değil, boş; yevmiye, talep, öneri, askı kaydı veya dönem kimliği).
/// Detail kişisel veri içermez. Lines yalnız JournalPosted'da doludur (kullanılan kur dahil).
/// </summary>
public sealed record AccountingChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid SubjectId,
    string Change,
    string Detail,
    IReadOnlyList<AccountingLineDto> Lines) : IAuditableEvent
{
    public string Summary => $"Muhasebe {SubjectId}: {Change} {Detail}".TrimEnd();
}
