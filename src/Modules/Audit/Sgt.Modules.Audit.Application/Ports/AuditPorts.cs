using Sgt.BuildingBlocks;
using Sgt.Modules.Audit.Application.Search;
using Sgt.Modules.Audit.Domain;

namespace Sgt.Modules.Audit.Application.Ports;

/// <summary>Denetim kaydına yalnızca ekleme yapılır (KK7).</summary>
public interface IAuditLog
{
    void Add(AuditEntry entry);
}

public interface IAuditSearch
{
    Task<IReadOnlyList<AuditEntryView>> Search(SearchAuditEntriesQuery query, CancellationToken ct);
}

public interface IAuditInbox : IInbox
{
}

public interface IAuditUnitOfWork : IUnitOfWork
{
}

public sealed record IncidentFilter(IncidentStatus? Status, IncidentCategory? Category, DateTimeOffset? From, DateTimeOffset? To, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IIncidentRepository
{
    /// <summary>Olayı notları ve zaman çizelgesiyle yükler; <see cref="Save"/> bu yüklemeyi izler.</summary>
    Task<SurveillanceIncident?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(SurveillanceIncident incident);

    /// <summary>Yüklenen olayın durum alanlarını ve yeni (eklenen) not/olay satırlarını yazar; sürüm sayacı artar (eşzamanlı değişiklik 409).</summary>
    void Save(SurveillanceIncident incident);

    /// <summary>Özet satırları (not/olay yüklenmez); en yeni önce, filtre SQL'de.</summary>
    Task<IReadOnlyList<SurveillanceIncident>> List(TenantId tenantId, IncidentFilter filter, CancellationToken ct);
}
