using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Contracts;

/// <summary>
/// Personel oyun yasağı sorgusu (Spec 040 KK2). Personel oyuncu kaydına bağlıysa (hr.employees:link_player) o oyuncu için yasak geçerlidir.
/// GamingFloor/Finance, <c>IPlayerStatusQuery</c> kalıbıyla bunu sorup personeli oyuncu olarak engeller; bu modül onlara dokunmaz.
/// </summary>
public interface IStaffGamingBanQuery
{
    Task<bool> IsBanned(TenantId tenantId, Guid playerId, CancellationToken ct);

    /// <summary>Birçok oyuncuyu tek okumada sorar (N+1 yok); yasaklı olanların kimlikleri döner.</summary>
    Task<IReadOnlySet<Guid>> BannedAmong(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct);
}

/// <summary>Personel oyun yasağı eklendi veya kaldırıldı (Spec 040 KK2). PlayerId bağlı oyuncu kaydıdır (yoksa null). Gerekçe metni taşınmaz.</summary>
public sealed record StaffGamingBanChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid BanId,
    string EmployeeNumber,
    Guid? PlayerId,
    bool IsActive) : IAuditableEvent
{
    public string Summary => $"Personel {EmployeeNumber} oyun yasağı {(IsActive ? "eklendi" : "kaldırıldı")}";
}
