using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Contracts;

/// <summary>Bordro koşusunun para birimi başına toplamı (Finance/Muhasebe ödemeyi buradan kaydeder). Kişi bilgisi yok.</summary>
public sealed record PayrollTotalDto(
    string Currency, int EmployeeCount, decimal Gross, decimal OvertimePay, decimal TroncPay, decimal AdvanceDeduction, decimal OtherDeduction,
    decimal IncomeTax, decimal EmployeeSocial, decimal EmployerSocial, decimal Net);

/// <summary>
/// Onaylı bordro ödendi (Spec 039 KK7). Bordro ödemesinin tek dış çıkışı: Finance/Muhasebe bu olayı tüketip kasa/defter kaydını yapar; İK ledger'a yazmaz.
/// Kişi bazlı veri taşımaz. EventId koşu kimliğinden deterministiktir (tekrar yayın aynı olay).
/// </summary>
public sealed record PayrollPaidV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid RunId,
    int Year,
    int Month,
    IReadOnlyList<PayrollTotalDto> Totals) : IAuditableEvent
{
    public string Summary => $"Bordro {Year}-{Month:00} ödendi ({Totals.Count} para birimi)";
}

/// <summary>Personel avansı onaylandı (Spec 039 KK2). Bordroda taksitle kesilir; Finance ödemeyi bu olayla yapar.</summary>
public sealed record StaffAdvanceApprovedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid AdvanceId,
    string EmployeeNumber,
    string Currency,
    decimal Amount,
    int Installments) : IAuditableEvent
{
    public string Summary => $"Avans onaylandı: personel {EmployeeNumber}, {Amount} {Currency}, {Installments} taksit";
}

/// <summary>Bahşiş havuzu onaylandı ve dağıtım kesinleşti (Spec 039 KK4). Bordroya bahşiş olarak yansır.</summary>
public sealed record TroncDistributedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid PoolId,
    DateOnly BusinessDate,
    string Currency,
    decimal Total,
    int ParticipantCount) : IAuditableEvent
{
    public string Summary => $"Bahşiş dağıtıldı: {BusinessDate:yyyy-MM-dd}, {Total} {Currency}, {ParticipantCount} kişi";
}

/// <summary>
/// Ücret adımı oldu (Spec 039 KK8): her talep/karar denetime düşer. Subject: Rates, Advance, Deduction, Tronc, PayrollRun.
/// Change: Requested, Approved, Rejected, Paid. Detail: kişisel veri içermeyen kısa bilgi.
/// </summary>
public sealed record PayrollChangedV1(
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
    public string Summary => $"{Subject} {Change} {Detail}".TrimEnd();
}
