using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

public sealed record VaultLineDto(string Instrument, string Currency, decimal Amount);

/// <summary>
/// Ana kasa işleminde istek, onay veya red oldu (Spec 015 KK9, Spec 016 KK9). Denetime düşer.
/// Kind: ExternalIn, ExternalOut, DrawerIssue, DrawerReturn, Count. Change: Requested, Approved, Rejected.
/// ShiftId yalnız çekmece devrinde dolu. SecondApprovalRequired: işlemde dört göz uygulandı mı.
/// Masa işlemlerinde (Spec 055/056; Kind: TableFill, TableCredit, TableDrop, TableDropCorrection) TableCode dolar; TableDrop/TableDropCorrection'da
/// DropSessionId ve VarianceFlagged (sayım farkı eşik ve üstü) da dolar. Eklenen alanlar isteğe bağlıdır (kırıcı değil).
/// </summary>
public sealed record VaultOperationChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid OperationId,
    string Kind,
    string Change,
    Guid? ShiftId,
    bool SecondApprovalRequired,
    IReadOnlyList<VaultLineDto> Lines,
    string? TableCode = null,
    Guid? DropSessionId = null,
    bool VarianceFlagged = false) : IAuditableEvent
{
    public string Summary => $"Ana kasa işlemi {OperationId}: {Kind} {Change}";
}
