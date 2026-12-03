using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

/// <summary>Buy-in / cash-out: kasiyerin açık vardiyası üzerinden. RequestId istemcinin idempotency anahtarıdır.</summary>
public sealed record CageAccountCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, Guid ShiftId, Instrument Instrument, string Currency, decimal Amount, AuditContext Audit);

/// <summary>Plak bozdurma (Spec 017 KK2).</summary>
public sealed record ExchangePlaqueCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, string? TableCode, string Currency, decimal Amount, AuditContext Audit);

/// <summary>El sonucu (Spec 017 KK3): Delta işaretlidir (kazanç +, kayıp −).</summary>
public sealed record RecordHandCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, string? TableCode, string Currency, decimal Delta, AuditContext Audit, decimal? Bet = null);

/// <summary>Oyuncu nakit verir, hesabına chip/plak girer (Spec 017 KK1).</summary>
public sealed class BuyInHandler(PlayerAccountOperation operation, IShiftRepository shifts, IClock clock)
    : ICommandHandler<CageAccountCommand, AccountTransactionResult>
{
    public Task<Result<AccountTransactionResult>> Handle(CageAccountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var shape = new AccountRequestShape(AccountTransactionKind.BuyIn, command.Instrument, command.Currency, command.Amount, command.ShiftId, null);
        return operation.Run(command.TenantId, command.RequestId, command.PlayerId, shape, valueGiving: true, async (account, policy) =>
        {
            var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
            return shift is null
                ? FinanceErrors.ShiftNotFound
                : account.BuyIn(command.RequestId, shift, command.Instrument, command.Currency, command.Amount, policy, command.Audit, clock.UtcNow);
        }, ct);
    }
}

/// <summary>
/// Hesaptaki değeri nakde çevirir (Spec 017 KK4). Kısıtlı oyuncu için istisnadır: mevcut bakiye nakde çevrilebilir,
/// yeni değer verilmez. Açık marker borcu kadar chip/plak, borç kapanmadan nakde çevrilemez (marker chip'i kilidi).
/// </summary>
public sealed class CashOutHandler(PlayerAccountOperation operation, IShiftRepository shifts, IMarkerExposureQuery markers, IClock clock)
    : ICommandHandler<CageAccountCommand, AccountTransactionResult>
{
    public Task<Result<AccountTransactionResult>> Handle(CageAccountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var shape = new AccountRequestShape(AccountTransactionKind.CashOut, command.Instrument, command.Currency, command.Amount, command.ShiftId, null);
        return operation.Run(command.TenantId, command.RequestId, command.PlayerId, shape, valueGiving: false, async (account, policy) =>
        {
            var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
            if (shift is null)
            {
                return FinanceErrors.ShiftNotFound;
            }

            var debt = command.Instrument == Instrument.Cash ? 0m : await markers.OpenDebt(command.TenantId, command.PlayerId, command.Currency.Trim().ToUpperInvariant(), ct);
            return account.CashOut(command.RequestId, shift, command.Instrument, command.Currency, command.Amount, debt, policy, command.Audit, clock.UtcNow);
        }, ct);
    }
}

/// <summary>Masada plak → chip bozdurma (Spec 017 KK2).</summary>
public sealed class ExchangePlaqueHandler(PlayerAccountOperation operation, IClock clock)
    : ICommandHandler<ExchangePlaqueCommand, AccountTransactionResult>
{
    public Task<Result<AccountTransactionResult>> Handle(ExchangePlaqueCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var shape = new AccountRequestShape(AccountTransactionKind.PlaqueExchange, Instrument.Plaque, command.Currency, command.Amount, null, command.TableCode);
        return operation.Run(command.TenantId, command.RequestId, command.PlayerId, shape, valueGiving: true, (account, policy) =>
            Task.FromResult(account.ExchangePlaque(command.RequestId, command.TableCode, command.Currency, command.Amount, policy, command.Audit, clock.UtcNow)), ct);
    }
}

/// <summary>
/// Inspector el sonu girişi (Spec 017 KK3). Kazanç değer verir (kısıtlı oyuncuda engelli); kayıp, olmuş bir oyunun
/// hesaba işlenmesidir ve serbesttir. Dört göz YOKTUR (sahip kararı: inspector el sonu tek dokunuş; sahibe sorulacak, bkz. docs/kararlar.md);
/// kazançta masa stoğu okunur (masa eksiye düşemez) ve kullanıcının iş günü kazanç toplamı eşiğe ulaşırsa işlem "Flagged" olayıyla işaretlenir.
/// </summary>
public sealed class RecordHandHandler(PlayerAccountOperation operation, IPlayerAccountQuery query, IClock clock)
    : ICommandHandler<RecordHandCommand, AccountTransactionResult>
{
    public Task<Result<AccountTransactionResult>> Handle(RecordHandCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var shape = new AccountRequestShape(AccountTransactionKind.HandResult, Instrument.Chips, command.Currency, command.Delta, null, command.TableCode);
        return operation.Run(command.TenantId, command.RequestId, command.PlayerId, shape, valueGiving: command.Delta > 0m, async (account, policy) =>
        {
            var table = command.TableCode?.Trim().ToUpperInvariant() ?? string.Empty;
            var currency = (command.Currency ?? string.Empty).Trim().ToUpperInvariant();
            var context = new HandContext(0m, 0m, command.Bet);
            if (command.Delta > 0m && table.Length > 0)
            {
                var day = BusinessDay.For(clock.LocalToday());
                context = new HandContext(
                    await query.TableChips(command.TenantId, table, currency, ct),
                    await query.HandWinsBy(command.TenantId, command.Audit.Actor, currency, day.Start, day.End, ct), command.Bet);
            }

            return account.RecordHand(command.RequestId, command.TableCode, currency, command.Delta, context, policy, command.Audit, clock.UtcNow);
        }, ct);
    }
}
