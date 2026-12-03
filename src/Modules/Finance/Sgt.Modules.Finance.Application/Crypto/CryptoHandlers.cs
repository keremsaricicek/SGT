using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Crypto;

/// <summary>Kripto alımı isteği (Spec 018 KK5). Rate: 1 birim kriptonun Currency karşılığı. Cüzdan adresi alınmaz.</summary>
public sealed record RequestCryptoPurchaseCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, Guid ShiftId, Instrument Target, string Network, string? TxReference, decimal CryptoAmount, decimal Rate,
    string Currency, AuditContext Audit);

public sealed record DecideCryptoPurchaseCommand(TenantId TenantId, Guid PurchaseId, bool Approve, AuditContext Audit);

/// <summary>Karşılık tutarının TRY değeri (kur tablosu, alış kuru); TRY ise aynı tutar. Aşağı yuvarlanır.</summary>
public sealed class TryValuation(IExchangeRateQuery rates, IClock clock)
{
    public DateTimeOffset Now => clock.UtcNow;

    public async Task<Result<decimal>> ToTry(TenantId tenantId, string currency, decimal amount, CancellationToken ct)
    {
        var c = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!SupportedCurrencies.IsSupported(c))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (c == SupportedCurrencies.Base)
        {
            return amount;
        }

        var rate = await rates.RateAt(tenantId, c, Now, ct);
        return rate is null || rate.Buy <= 0m ? FinanceErrors.RateUnavailable : decimal.Round(amount * rate.Buy, 2, MidpointRounding.ToZero);
    }

    /// <summary>
    /// Ağın referans (piyasa) kuru, <paramref name="currency"/> cinsinden: tesis ayarındaki TRY referansı, TRY dışı para biriminde kur tablosunun alış kuruyla çevrilir.
    /// Referans veya kur yoksa 0 döner (çağıran reddeder; güvenli varsayılan).
    /// </summary>
    public async Task<decimal> ReferenceRate(TenantId tenantId, CryptoPolicy policy, string network, string currency, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var reference = policy.ReferenceRateTry(network?.Trim().ToUpperInvariant() ?? string.Empty);
        var c = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (reference is null || !SupportedCurrencies.IsSupported(c))
        {
            return 0m;
        }

        if (c == SupportedCurrencies.Base)
        {
            return reference.Value;
        }

        var rate = await rates.RateAt(tenantId, c, Now, ct);
        return rate is null || rate.Buy <= 0m ? 0m : decimal.Round(reference.Value / rate.Buy, CryptoPurchase.CryptoDecimals, MidpointRounding.ToZero);
    }
}

public sealed class RequestCryptoPurchaseHandler(
    AccountSession session, ICryptoPurchaseRepository purchases, IShiftRepository shifts, ICryptoPolicyProvider policies, TryValuation valuation)
    : ICommandHandler<RequestCryptoPurchaseCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestCryptoPurchaseCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await purchases.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.PlayerId, command.ShiftId, command.Target, command.Network, command.TxReference, command.CryptoAmount, command.Rate, command.Currency)
                ? existing.Id
                : FinanceErrors.DuplicateKeyMismatch;
        }

        var account = await session.Load(command.TenantId, command.PlayerId, valueGiving: true, ct);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var network = command.Network?.Trim().ToUpperInvariant() ?? string.Empty;
        var reference = CryptoPurchase.NormalizeReference(command.TxReference) ?? string.Empty;
        if (reference.Length > 0 && reference.Length <= CryptoPurchase.MaxReferenceLength && await purchases.ReferenceExists(command.TenantId, network, reference, ct))
        {
            return FinanceErrors.DuplicateCryptoReference;
        }

        var amount = CryptoPurchase.Convert(command.CryptoAmount, command.Rate);
        var tryEquivalent = amount > 0m ? await valuation.ToTry(command.TenantId, command.Currency, amount, ct) : 0m;
        if (tryEquivalent.IsFailure)
        {
            return tryEquivalent.Error;
        }

        var policy = await policies.Get(command.TenantId, ct);
        var referenceRate = await valuation.ReferenceRate(command.TenantId, policy, network, command.Currency, ct);
        var purchase = CryptoPurchase.Request(
            command.RequestId, account.Value, shift, command.Target, command.Network!, command.TxReference, command.CryptoAmount, command.Rate, command.Currency,
            tryEquivalent.Value, referenceRate, policy, command.Audit, valuation.Now);
        if (purchase.IsFailure)
        {
            return purchase.Error;
        }

        purchases.Add(purchase.Value);
        await session.Commit(ct);
        return purchase.Value.Id;
    }
}

/// <summary>Müdür kararı (KK6). Onayda oyuncu kısıtı, tavan, çekmece, güncel TRY karşılığı ve kurun referans kurdan sapması yeniden okunur; red serbesttir.</summary>
public sealed class DecideCryptoPurchaseHandler(
    AccountSession session, ICryptoPurchaseRepository purchases, IShiftRepository shifts, ICryptoPolicyProvider policies, TryValuation valuation)
    : ICommandHandler<DecideCryptoPurchaseCommand>
{
    public async Task<Result> Handle(DecideCryptoPurchaseCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var purchase = await purchases.Get(command.TenantId, command.PurchaseId, ct);
        if (purchase is null)
        {
            return FinanceErrors.CryptoPurchaseNotFound;
        }

        var account = await session.Load(command.TenantId, purchase.PlayerId, valueGiving: command.Approve, ct);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var shift = command.Approve ? await shifts.Get(command.TenantId, purchase.ShiftId, ct) : null;
        var current = command.Approve ? await valuation.ToTry(command.TenantId, purchase.Currency, purchase.Amount, ct) : 0m;
        if (current.IsFailure)
        {
            return current.Error;
        }

        var policy = await policies.Get(command.TenantId, ct);
        var referenceRate = command.Approve ? await valuation.ReferenceRate(command.TenantId, policy, purchase.Network, purchase.Currency, ct) : 0m;
        var decided = purchase.Decide(account.Value, shift, command.Approve, current.Value, referenceRate, policy, command.Audit, valuation.Now);
        if (decided.IsFailure)
        {
            return decided;
        }

        if (decided.Value is { } tx)
        {
            session.Add(tx);
        }

        await session.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListCryptoPurchasesQuery(TenantId TenantId, Guid? PlayerId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed record CryptoPurchasePage(IReadOnlyList<CryptoPurchaseView> Items, string? NextCursor);

public sealed class ListCryptoPurchasesHandler(ICryptoPurchaseQuery query) : IQueryHandler<ListCryptoPurchasesQuery, CryptoPurchasePage>
{
    public const int MaxLimit = 100;

    public async Task<CryptoPurchasePage> Handle(ListCryptoPurchasesQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var (before, beforeId) = Markers.Cursor.Parse(request.Cursor);
        var rows = await query.List(request.TenantId, new CryptoPurchaseFilter(request.PlayerId, request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new CryptoPurchasePage(items, rows.Count > limit ? Markers.Cursor.Format(items[^1].RequestedAt, items[^1].Id) : null);
    }
}
