using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface ICashCompPayoutRepository
{
    Task<bool> Exists(TenantId tenantId, Guid compId, CancellationToken ct);

    void Add(CashCompPayout payout);
}

public interface IFinanceInbox : IInbox
{
}
