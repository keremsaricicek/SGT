using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.Audit.Infrastructure.Persistence;

namespace Sgt.Modules.Audit.Infrastructure;

/// <summary>Gözetim olayı kapatma talepleri ortak onay kutusuna açılır (Spec 080/082).</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("audit.incidents", "Gözetim olayı kapatma", "surveillance.incidents:approve_close", "/api/v1/audit/incidents/{id}/close-decision",
            Where: "status = 'ClosePending'", RequesterColumn: "close_requested_by", RequestedAtColumn: "close_requested_at", LabelColumn: "title"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("Audit", sp.GetRequiredService<AuditDbContext>(), Tables));
}
