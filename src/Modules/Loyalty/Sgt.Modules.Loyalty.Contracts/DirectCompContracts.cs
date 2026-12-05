using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Contracts;

/// <summary>
/// Doğrudan comp'ta adım oldu (Spec 022 KK7). Denetime düşer.
/// Change: Granted, PendingApproval, Approved, Rejected. Kind: Food, Room, Transport, Cashback, Cash.
/// TryRate: kullanılan kur (1 birim = kaç TRY; TRY için 1); TryAmount: o kurla TRY karşılığı.
/// </summary>
public sealed record DirectCompChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid CompId,
    Guid PlayerId,
    string Change,
    string Kind,
    string Currency,
    decimal Amount,
    decimal TryRate,
    decimal TryAmount) : IAuditableEvent
{
    public string Summary => $"Comp {CompId}: {Change} {Kind}";
}

/// <summary>
/// Nakit değer taşıyan comp (Cashback veya Nakit) etkin oldu; Finance kasa çıkışı için tüketir (Spec 022 KK5).
/// Granted/Approved anında bir kez üretilir. ApprovedBy: onay gerektirdiyse onaylayan, yoksa null.
/// </summary>
public sealed record CashCompGrantedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid CompId,
    Guid PlayerId,
    string Kind,
    string Currency,
    decimal Amount,
    decimal TryRate,
    decimal TryAmount,
    Guid? ApprovedBy) : IAuditableEvent
{
    public string Summary => $"Nakit comp {CompId}: {Kind} {Amount} {Currency}";
}

/// <summary>Oyuncunun bir para birimindeki etkin Food comp toplamı.</summary>
public sealed record PlayerCompTotal(string Currency, decimal Amount);

/// <summary>
/// Diğer modüllerin (F&amp;B ödemesi) oyuncunun verilmiş yemek/içecek comp hakkını okuması. Yalnızca etkin (Granted/Approved) Food türü sayılır;
/// tüketim izi çağıran modülde tutulur (Spec 033).
/// </summary>
public interface IPlayerCompQuery
{
    Task<IReadOnlyList<PlayerCompTotal>> EffectiveFoodComp(TenantId tenantId, Guid playerId, CancellationToken ct);
}
