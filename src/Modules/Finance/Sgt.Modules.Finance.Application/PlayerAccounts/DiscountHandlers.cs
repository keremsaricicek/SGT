using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

/// <summary>Discount (kayıp iadesi) isteği (Spec 017 KK5). Not serbest metindir: kişisel veya sağlık verisi yazılmaz.</summary>
public sealed record RequestDiscountCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, string Currency, decimal Amount, string? Note, AuditContext Audit);

public sealed record DecideDiscountCommand(TenantId TenantId, Guid TransactionId, bool Approve, AuditContext Audit);

/// <summary>Net kayıp (discount tabanı) iş günü içinde hesaplanır; kısıtlı oyuncuya discount verilmez.</summary>
internal static class DiscountBase
{
    public static async Task<(decimal Loss, decimal Granted)> Read(
        IPlayerAccountQuery query, PlayerAccount account, string currency, Guid? excludeId, IClock clock, CancellationToken ct)
    {
        var day = BusinessDay.For(clock.LocalToday());
        var c = currency.Trim().ToUpperInvariant();
        var flow = await query.Flow(account.TenantId, account.PlayerId, c, day.Start, day.End, excludeId, ct);
        return (account.NetLoss(flow.NetFlow, c), flow.Discounted);
    }
}

public sealed class RequestDiscountHandler(
    IPlayerAccountRepository accounts, IPlayerAccountQuery query, IPlayerStatusQuery players, IPlayerAccountPolicyProvider policies, IFinanceUnitOfWork unitOfWork,
    IClock clock)
    : ICommandHandler<RequestDiscountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestDiscountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await accounts.GetTransaction(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.PlayerId, AccountTransactionKind.Discount, Instrument.Cash, command.Currency, command.Amount, null, null, command.Note)
                ? existing.Id
                : FinanceErrors.DuplicateKeyMismatch;
        }

        var player = await players.GetStatus(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return FinanceErrors.PlayerNotFound;
        }

        if (player.IsRestricted)
        {
            return FinanceErrors.PlayerRestricted;
        }

        var account = await accounts.GetAccount(command.TenantId, command.PlayerId, ct);
        var (lossBase, granted) = await DiscountBase.Read(query, account, command.Currency, null, clock, ct);
        var request = account.RequestDiscount(
            command.RequestId, command.Currency, command.Amount, command.Note, lossBase, granted, await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (request.IsFailure)
        {
            return request.Error;
        }

        accounts.Add(request.Value);
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed class DecideDiscountHandler(
    IPlayerAccountRepository accounts, IPlayerAccountQuery query, IPlayerStatusQuery players, IPlayerAccountPolicyProvider policies, IFinanceUnitOfWork unitOfWork,
    IClock clock)
    : ICommandHandler<DecideDiscountCommand>
{
    public async Task<Result> Handle(DecideDiscountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var discount = await accounts.GetTransaction(command.TenantId, command.TransactionId, ct);
        if (discount is null || discount.Kind != AccountTransactionKind.Discount)
        {
            return FinanceErrors.AccountTransactionNotFound;
        }

        // Onayda kısıt, tavan oranı ve net kayıp yeniden okunur (dört göz onayda da denetler). Red her zaman serbesttir.
        if (command.Approve)
        {
            var player = await players.GetStatus(command.TenantId, discount.PlayerId, ct);
            if (player is null)
            {
                return FinanceErrors.PlayerNotFound;
            }

            if (player.IsRestricted)
            {
                return FinanceErrors.PlayerRestricted;
            }
        }

        var account = await accounts.GetAccount(command.TenantId, discount.PlayerId, ct);
        var (lossBase, granted) = await DiscountBase.Read(query, account, discount.Currency, discount.Id, clock, ct);
        var decided = account.DecideDiscount(discount, command.Approve, lossBase, granted, await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
