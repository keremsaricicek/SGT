using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

/// <summary>Hesap işleminin sonucu. Saklanan kayıttan kurulur: tekrar istekte yeniden hesaplama yoktur (KK8).</summary>
public sealed record AccountTransactionResult(
    Guid TransactionId, string Kind, string Status, string Instrument, string Currency, decimal Amount, IReadOnlyList<AccountMovementView> Movements)
{
    public static AccountTransactionResult From(PlayerAccountTransaction tx)
    {
        ArgumentNullException.ThrowIfNull(tx);
        return new(
            tx.Id, tx.Kind.ToString(), tx.Decision.Status.ToString(), tx.Instrument.ToString(), tx.Currency, tx.Amount,
            tx.Entries.Select(e => new AccountMovementView(e.Holder.ToString(), e.Instrument.ToString(), e.Currency, e.Amount)).ToList());
    }
}

/// <summary>Anında tamamlanan hesap işlemlerinin ortak adımları: idempotency (KK8), oyuncu ve kısıt kontrolü (KK6), kaydetme.</summary>
public sealed class PlayerAccountOperation(
    IPlayerAccountRepository accounts, IPlayerStatusQuery players, IPlayerAccountPolicyProvider policies, IFinanceUnitOfWork unitOfWork)
{
    /// <param name="valueGiving">Oyuncuya değer veriyorsa kısıtlı oyuncuda engellenir; cash-out ve kayıp işleme istisnadır.</param>
    public async Task<Result<AccountTransactionResult>> Run(
        TenantId tenantId, Guid requestId, Guid playerId, AccountRequestShape shape, bool valueGiving,
        Func<PlayerAccount, PlayerAccountPolicy, Task<Result<PlayerAccountTransaction>>> execute, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(execute);
        var existing = await accounts.GetTransaction(tenantId, requestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(playerId, shape.Kind, shape.Instrument, shape.Currency, shape.Amount, shape.ShiftId, shape.TableCode, null)
                ? AccountTransactionResult.From(existing)
                : FinanceErrors.DuplicateKeyMismatch;
        }

        var player = await players.GetStatus(tenantId, playerId, ct);
        if (player is null)
        {
            return FinanceErrors.PlayerNotFound;
        }

        if (valueGiving && player.IsRestricted)
        {
            return FinanceErrors.PlayerRestricted;
        }

        var account = await accounts.GetAccount(tenantId, playerId, ct);
        var transaction = await execute(account, await policies.Get(tenantId, ct));
        if (transaction.IsFailure)
        {
            return transaction.Error;
        }

        accounts.Add(transaction.Value);
        await unitOfWork.Commit(ct);
        return AccountTransactionResult.From(transaction.Value);
    }
}

/// <summary>İsteğin idempotency karşılaştırması için şekli (tür, araç, para birimi, işaretli tutar, vardiya, masa).</summary>
public sealed record AccountRequestShape(AccountTransactionKind Kind, Instrument Instrument, string Currency, decimal Amount, Guid? ShiftId, string? TableCode);
