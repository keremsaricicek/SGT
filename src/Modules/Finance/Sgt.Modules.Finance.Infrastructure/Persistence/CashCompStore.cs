using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class CashCompPayoutRepository(FinanceDbContext db) : ICashCompPayoutRepository
{
    public Task<bool> Exists(TenantId tenantId, Guid compId, CancellationToken ct) =>
        db.CashCompPayouts.AsNoTracking().AnyAsync(p => p.TenantId == tenantId.Value && p.CompId == compId, ct);

    public void Add(CashCompPayout payout) => db.CashCompPayouts.Add(new CashCompPayoutRow
    {
        TenantId = payout.TenantId.Value, CompId = payout.CompId, PlayerId = payout.PlayerId, Kind = payout.Kind,
        Currency = payout.Amount.Currency, Amount = payout.Amount.Amount, TryRate = payout.TryRate, TryAmount = payout.TryAmount,
        ApprovedBy = payout.ApprovedBy, ActorId = payout.Audit.Actor.Value, Terminal = payout.Audit.Terminal,
        ReasonCode = payout.Audit.Reason.Value, CorrelationId = payout.Audit.CorrelationId, GrantedAt = payout.GrantedAt,
        ReceivedAt = payout.ReceivedAt, Status = "Pending",
    });
}

internal sealed class FinanceInbox(FinanceDbContext db, IClock clock) : EfInbox<FinanceDbContext>(db, clock), IFinanceInbox;
