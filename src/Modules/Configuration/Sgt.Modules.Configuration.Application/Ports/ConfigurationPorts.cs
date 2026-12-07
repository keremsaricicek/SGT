using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Domain;

namespace Sgt.Modules.Configuration.Application.Ports;

public interface IExchangeRateStore
{
    void Add(ExchangeRate rate);

    Task<ExchangeRate?> LatestBefore(TenantId tenantId, string currency, DateTimeOffset at, CancellationToken ct);
}

/// <summary>Olayı modülün outbox'ına ekler; unit of work ile aynı transaction'da yazılır.</summary>
public interface IConfigurationOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

public interface IConfigurationUnitOfWork : IUnitOfWork
{
}

/// <summary>Tenant işaretleri (append-only).</summary>
public interface ITenantMarkerStore
{
    void Add(TenantMarker marker);

    Task<bool> Exists(TenantId tenantId, string code, CancellationToken ct);
}

/// <summary>Ortak kod listeleri. Güncelleme için kayıt <see cref="Get"/> ile izlenir (xmin eşzamanlılık); Commit yazar.</summary>
public interface ICodeListStore
{
    Task<CodeListEntry?> Get(TenantId tenantId, string list, string code, CancellationToken ct);

    Task<IReadOnlyList<CodeListEntry>> List(TenantId tenantId, string list, bool includeInactive, CancellationToken ct);

    void Add(CodeListEntry entry);

    /// <summary>Okunmuş (izlenen) kaydın değişen alanlarını satıra yazar.</summary>
    void Update(CodeListEntry entry);
}
