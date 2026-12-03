using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

/// <summary>Kripto alımı kayıtları (Spec 018). Kayıtlar izlenir, commit'te yazılır.</summary>
public interface ICryptoPurchaseRepository
{
    Task<CryptoPurchase?> Get(TenantId tenantId, Guid purchaseId, CancellationToken ct);

    /// <summary>(ağ, tx referansı) tesiste kayıtlı mı (reddedilmiş olanlar dahil).</summary>
    Task<bool> ReferenceExists(TenantId tenantId, string network, string txReference, CancellationToken ct);

    void Add(CryptoPurchase purchase);
}

public interface ICryptoPolicyProvider
{
    Task<CryptoPolicy> Get(TenantId tenantId, CancellationToken ct);
}

public sealed record CryptoPurchaseView(
    Guid Id,
    Guid PlayerId,
    string Network,
    string TxReference,
    decimal CryptoAmount,
    decimal Rate,
    string Currency,
    decimal Amount,
    decimal TryEquivalent,
    decimal? ApprovedTryEquivalent,
    string Target,
    string Status,
    Guid ShiftId,
    DateTimeOffset RequestedAt,
    Guid RequestedBy,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt);

public sealed record CryptoPurchaseFilter(Guid? PlayerId, DecisionStatus? Status, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

public interface ICryptoPurchaseQuery
{
    Task<IReadOnlyList<CryptoPurchaseView>> List(TenantId tenantId, CryptoPurchaseFilter filter, CancellationToken ct);
}
