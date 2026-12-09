using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.HumanResources.Infrastructure.Persistence;

namespace Sgt.Modules.HumanResources.Infrastructure;

/// <summary>Bu modülün bekleyen dört göz talepleri ortak onay kutusuna açılır (Spec 080). Tablo/izin/karar yolu sabittir; yeni talep türü = bir satır.</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("hr.leave_requests", "İzin talebi", "hr.leave:approve", "/api/v1/hr/leaves/{id}/decision", RequesterColumn: "actor_id", LabelColumn: "kind"),
        new("hr.overtime_requests", "Fazla mesai", "hr.overtime:approve", "/api/v1/hr/overtime/{id}/decision", RequesterColumn: "actor_id", LabelColumn: "minutes"),
        new("hr.payroll_rates", "Bordro oranları", "hr.payroll_rates:approve", "/api/v1/hr/payroll/rates/{id}/decision", RequesterColumn: "actor_id"),
        new("hr.advances", "Avans", "hr.advances:approve", "/api/v1/hr/advances/{id}/decision", RequesterColumn: "actor_id", AmountColumn: "amount", CurrencyColumn: "currency"),
        new("hr.deductions", "Kesinti", "hr.deductions:approve", "/api/v1/hr/deductions/{id}/decision", RequesterColumn: "actor_id", AmountColumn: "amount", CurrencyColumn: "currency", LabelColumn: "label"),
        new("hr.tronc_pools", "Tronc havuzu", "hr.tronc:approve", "/api/v1/hr/tronc/{id}/decision", RequesterColumn: "actor_id", AmountColumn: "total", CurrencyColumn: "currency"),
        new("hr.payroll_item_cancellations", "Bordro kalemi iptali", "hr.payroll_cancellations:approve", "/api/v1/hr/payroll/cancellations/{id}/decision", RequesterColumn: "actor_id", AmountColumn: "remaining", CurrencyColumn: "currency"),
        new("hr.payroll_runs", "Bordro çalıştırma", "hr.payroll:approve", "/api/v1/hr/payroll/runs/{id}/decision", RequesterColumn: "actor_id"),
        new("hr.employee_anonymizations", "Personel anonimleştirme", "hr.employees:anonymize_approve", "/api/v1/hr/employees/{extra}/anonymizations/{id}/decision", RequesterColumn: "actor_id", ExtraColumn: "employee_id"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("HumanResources", sp.GetRequiredService<HrDbContext>(), Tables));
}
