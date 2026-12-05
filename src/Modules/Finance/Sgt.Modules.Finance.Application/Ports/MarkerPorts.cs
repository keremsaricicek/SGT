using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

/// <summary>Marker (Spec 018). Kayıtlar izlenir, commit'te yazılır.</summary>
public interface IMarkerRepository
{
    Task<Marker?> Get(TenantId tenantId, Guid markerId, CancellationToken ct);

    /// <summary>Geri ödeme anahtarı (tesis başına benzersiz) başka bir marker'da kullanılmış mı.</summary>
    Task<bool> RepaymentKeyUsed(TenantId tenantId, Guid repaymentId, CancellationToken ct);

    void Add(Marker marker);
}

/// <summary>Oyuncunun açık marker borcu (cash-out kilidi için): onaylı marker anaparası − geri ödemeler, para birimi bazında.</summary>
public interface IMarkerExposureQuery
{
    Task<decimal> OpenDebt(TenantId tenantId, Guid playerId, string currency, CancellationToken ct);
}

/// <summary>Marker tesis politikası (tavan, azami vade); varsayılanı güvenlidir.</summary>
public interface IMarkerPolicyProvider
{
    Task<MarkerPolicy> Get(TenantId tenantId, CancellationToken ct);
}

public enum MarkerListStatus
{
    Pending,
    Open,
    Overdue,
    Settled,
    Rejected,
}

public sealed record MarkerView(
    Guid Id,
    Guid PlayerId,
    string Currency,
    decimal Amount,
    decimal Repaid,
    decimal Outstanding,
    DateOnly DueDate,
    string Status,
    bool Overdue,
    Guid ShiftId,
    string Note,
    DateTimeOffset RequestedAt,
    Guid RequestedBy,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt);

public sealed record MarkerFilter(Guid? PlayerId, MarkerListStatus? Status, DateOnly Today, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

/// <summary>Marker okuma modeli: filtre ve sayfalama SQL'de yapılır (tahsilat takibi).</summary>
public interface IMarkerQuery
{
    Task<IReadOnlyList<MarkerView>> List(TenantId tenantId, MarkerFilter filter, CancellationToken ct);
}
