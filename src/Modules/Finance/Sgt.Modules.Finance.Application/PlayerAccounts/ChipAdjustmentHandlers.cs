using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

/// <summary>Chip getirme (+) / çekme (−) isteği. RequestId, GamingFloor giriş isteğinin kimliğidir (idempotency).</summary>
public sealed record RequestChipAdjustmentCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, string? TableCode, string Currency, decimal Delta, AuditContext Audit);

/// <summary>
/// Oyuncunun masaya chip getirmesi/çekmesi, Finance'te dört gözlü bekleyen işlem olarak açılır (Finans denetimi F4: GamingFloor ChipsInFront ile oyuncu hesabı
/// ayrışmasın). Değer ancak ikinci kişinin onayında deftere girer. Getirme (+) oyuncuya değer yazar: kısıtlı oyuncuda engellenir; çekme (−) serbesttir.
/// Aynı anahtarla tekrar istek saklanan kaydı döner; farklı içerik uyuşmazlıktır.
/// </summary>
public sealed class RequestChipAdjustmentHandler(
    IPlayerAccountRepository accounts, IPlayerStatusQuery players, IPlayerAccountPolicyProvider policies, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestChipAdjustmentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestChipAdjustmentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await accounts.GetTransaction(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            var table = command.TableCode?.Trim().ToUpperInvariant();
            return existing.IsSameRequest(command.PlayerId, AccountTransactionKind.ChipAdjustment, Instrument.Chips, command.Currency, command.Delta, null, null, $"Masa {table}")
                ? existing.Id
                : FinanceErrors.DuplicateKeyMismatch;
        }

        var player = await players.GetStatus(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return FinanceErrors.PlayerNotFound;
        }

        if (command.Delta > 0m && player.IsRestricted)
        {
            return FinanceErrors.PlayerRestricted;
        }

        var account = await accounts.GetAccount(command.TenantId, command.PlayerId, ct);
        var requested = account.RequestChipAdjustment(command.RequestId, command.TableCode, command.Currency, command.Delta, await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (requested.IsFailure)
        {
            return requested.Error;
        }

        accounts.Add(requested.Value);
        await unitOfWork.Commit(ct);
        return requested.Value.Id;
    }
}

public sealed record DecideChipAdjustmentCommand(TenantId TenantId, Guid TransactionId, bool Approve, AuditContext Audit);

/// <summary>İkinci kişi chip getirme/çekme isteğini onaylar veya reddeder. Onayda kısıt (getirmede), tavan ve hesap chip'i yeniden okunur.</summary>
public sealed class DecideChipAdjustmentHandler(
    IPlayerAccountRepository accounts, IPlayerStatusQuery players, IPlayerAccountPolicyProvider policies, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideChipAdjustmentCommand>
{
    public async Task<Result> Handle(DecideChipAdjustmentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var adjustment = await accounts.GetTransaction(command.TenantId, command.TransactionId, ct);
        if (adjustment is null || adjustment.Kind != AccountTransactionKind.ChipAdjustment)
        {
            return FinanceErrors.AccountTransactionNotFound;
        }

        if (command.Approve && adjustment.Amount > 0m)
        {
            var player = await players.GetStatus(command.TenantId, adjustment.PlayerId, ct);
            if (player is null)
            {
                return FinanceErrors.PlayerNotFound;
            }

            if (player.IsRestricted)
            {
                return FinanceErrors.PlayerRestricted;
            }
        }

        var account = await accounts.GetAccount(command.TenantId, adjustment.PlayerId, ct);
        var decided = account.DecideChipAdjustment(adjustment, command.Approve, await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>
/// GamingFloor chip getirme/çekme olayını (PlayerChipsChangedV1, Kind = Adjustment) Finance'te dört gözlü işleme bağlar. İş kuralı reddi dead-letter'a düşürmez:
/// açık kayıt (<see cref="RejectedHandResult"/>, Kind = Adjustment) ve denetim olayı yazılır; geçici neden Retryable kalır.
/// </summary>
public sealed class ChipAdjustmentConsumer(
    RequestChipAdjustmentHandler requests, IRejectedHandRepository rejected, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork, IClock clock)
    : IIntegrationEventHandler<PlayerChipsChangedV1>
{
    private const string HandlerName = nameof(ChipAdjustmentConsumer);

    public async Task Handle(PlayerChipsChangedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (e.Kind != "Adjustment" || await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        var result = await requests.Handle(new RequestChipAdjustmentCommand(e.TenantId, e.RequestId, e.PlayerId, e.TableCode, e.Currency, e.ChipDelta, e.Audit), ct);
        if (result.IsFailure && !await rejected.Exists(e.TenantId, e.RequestId, ct))
        {
            rejected.Add(new RejectedHandResult(
                e.TenantId, e.RequestId, e.PlayerId, e.TableCode, e.Currency, e.ChipDelta, result.Error.Code, e.Audit, e.OccurredAt, clock.UtcNow,
                RejectedHandResult.StatusFor(result.Error.Code), null, null, null, RejectedHandResult.AdjustmentKind));
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}
