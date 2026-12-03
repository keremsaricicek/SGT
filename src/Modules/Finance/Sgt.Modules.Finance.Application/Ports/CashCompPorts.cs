using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface ICashCompPayoutRepository
{
    Task<bool> Exists(TenantId tenantId, Guid compId, CancellationToken ct);

    /// <summary>Kaydı değişiklik izlemeyle yükler (ödeme ve onay için).</summary>
    Task<CashCompPayout?> Get(TenantId tenantId, Guid compId, CancellationToken ct);

    void Add(CashCompPayout payout);
}

/// <summary>Nakit comp ödeme politikası (tesis ayarı); varsayılanı güvenlidir.</summary>
public interface ICompPayoutPolicyProvider
{
    Task<CompPayoutPolicy> Get(TenantId tenantId, CancellationToken ct);
}

/// <summary>Nakit comp okuma modeli: filtre ve sayfalama SQL'de yapılır.</summary>
public interface ICashCompPayoutQuery
{
    Task<IReadOnlyList<CashCompPayoutView>> List(TenantId tenantId, CashCompPayoutFilter filter, CancellationToken ct);

    /// <summary>Kasiyerin [from, to) aralığında ÖDEDİĞİ nakit comp TRY toplamı (günlük limit).</summary>
    Task<decimal> PaidTotalTryBy(TenantId tenantId, UserId cashier, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}

public sealed record CashCompPayoutFilter(CashCompPayoutStatus? Status, DateTimeOffset? BeforeGrantedAt, Guid? BeforeId, int Take);

public sealed record CashCompPayoutView(
    Guid CompId, Guid PlayerId, string Kind, string Currency, decimal Amount, decimal TryAmount, string Status, Guid? ShiftId,
    DateTimeOffset GrantedAt, Guid? RequestedBy, Guid? PaidBy, DateTimeOffset? PaidAt);

public interface IFinanceInbox : IInbox
{
}
