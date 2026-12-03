using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum CryptoChangeKind
{
    Requested,
    Approved,
    Rejected,
}

/// <summary>Denetime düşecek kripto olayı.</summary>
public sealed record CryptoChange(Guid Id, CryptoChangeKind Kind, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>
/// Kripto ile para alımı kaydı (Spec 018): oyuncu aracı ödeme servisi üzerinden kripto öder; kasiyer kaydı açar, müdür dört gözle onaylar.
/// Onayda çekmeceden oyuncu hesabına chip/plak geçer. Karşılık tutarı = kripto miktarı × kur (2 hane, aşağı yuvarlama).
/// (ağ, tx referansı) tesis başına tektir. Kripto ile kazanç ödemesi bu spec'te yoktur.
/// </summary>
public sealed class CryptoPurchase
{
    public const int MaxReferenceLength = 100;
    public const int CryptoDecimals = 8;

    private readonly List<CryptoChange> _pending = [];

    private CryptoPurchase(
        Guid id, TenantId tenantId, Guid playerId, Guid shiftId, Instrument target, string network, string txReference, decimal cryptoAmount, decimal rate,
        string currency, decimal amount, decimal tryEquivalent, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision,
        AuditContext? decisionAudit, decimal? approvedTryEquivalent, Guid? transactionId)
    {
        Id = id;
        TenantId = tenantId;
        PlayerId = playerId;
        ShiftId = shiftId;
        Target = target;
        Network = network;
        TxReference = txReference;
        CryptoAmount = cryptoAmount;
        Rate = rate;
        Currency = currency;
        Amount = amount;
        TryEquivalent = tryEquivalent;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
        ApprovedTryEquivalent = approvedTryEquivalent;
        TransactionId = transactionId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    public Guid ShiftId { get; }

    /// <summary>Oyuncu hesabına girecek araç: Chips veya Plaque.</summary>
    public Instrument Target { get; }

    public string Network { get; }

    public string TxReference { get; }

    public decimal CryptoAmount { get; }

    /// <summary>1 birim kriptonun <see cref="Currency"/> karşılığı (istekte girilen kur).</summary>
    public decimal Rate { get; }

    public string Currency { get; }

    /// <summary>Karşılık tutarı: oyuncu hesabına girecek değer.</summary>
    public decimal Amount { get; }

    /// <summary>İstek anındaki TRY karşılığı (kur tablosundan).</summary>
    public decimal TryEquivalent { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    /// <summary>Onay anında yeniden okunan TRY karşılığı.</summary>
    public decimal? ApprovedTryEquivalent { get; private set; }

    public Guid? TransactionId { get; private set; }

    public IReadOnlyList<CryptoChange> PendingChanges => _pending;

    public static Result<CryptoPurchase> Request(
        Guid id, PlayerAccount account, CashierShift shift, Instrument target, string network, string? txReference, decimal cryptoAmount, decimal rate,
        string currency, decimal tryEquivalent, decimal referenceRate, CryptoPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        var n = network?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!policy.Networks.Contains(n))
        {
            return FinanceErrors.UnsupportedNetwork;
        }

        var reference = NormalizeReference(txReference);
        if (string.IsNullOrEmpty(reference) || reference.Length > MaxReferenceLength)
        {
            return FinanceErrors.TxReferenceRequired;
        }

        if (!IsValidCrypto(cryptoAmount) || !IsValidCrypto(rate))
        {
            return FinanceErrors.InvalidCryptoAmount;
        }

        var c = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!SupportedCurrencies.IsSupported(c))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (target is not (Instrument.Chips or Instrument.Plaque))
        {
            return FinanceErrors.InvalidInstrument;
        }

        if (referenceRate <= 0m)
        {
            return FinanceErrors.RateUnavailable;
        }

        if (!policy.IsRateWithinTolerance(rate, referenceRate))
        {
            return FinanceErrors.RateDeviation;
        }

        var amount = Convert(cryptoAmount, rate);
        if (!CageAmounts.IsValidPositive(amount) || tryEquivalent <= 0m)
        {
            return FinanceErrors.InvalidAmount;
        }

        if (policy.IsAboveCeiling(c, amount))
        {
            return FinanceErrors.AmountAboveCeiling;
        }

        if (shift.TenantId != account.TenantId)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var operable = shift.CanOperate(audit);
        if (operable.IsFailure)
        {
            return operable.Error;
        }

        var drawer = shift.CanApplyCustody([new CustodyEntry(id, target, c, -amount)]);
        if (drawer.IsFailure)
        {
            return drawer.Error;
        }

        var purchase = new CryptoPurchase(
            id, account.TenantId, account.PlayerId, shift.Id, target, n, reference, cryptoAmount, rate, c, amount, tryEquivalent, audit, at,
            FourEyesDecision.Request(audit.Actor), null, null, null);
        purchase.Record(CryptoChangeKind.Requested, audit, at);
        return purchase;
    }

    /// <summary>Tx referansı normalize edilir (kırp + büyük harf): hex hash'in iki yazımı aynı işlemdir; tek kayıt kuralı buna göre işler.</summary>
    public static string? NormalizeReference(string? txReference) => txReference?.Trim().ToUpperInvariant();

    /// <summary>Karşılık tutarı: miktar × kur, 2 hane, aşağı yuvarlama. Geçersiz girdide 0.</summary>
    public static decimal Convert(decimal cryptoAmount, decimal rate) =>
        IsValidCrypto(cryptoAmount) && IsValidCrypto(rate) ? decimal.Round(cryptoAmount * rate, 2, MidpointRounding.ToZero) : 0m;

    public static CryptoPurchase Restore(
        Guid id, TenantId tenantId, Guid playerId, Guid shiftId, Instrument target, string network, string txReference, decimal cryptoAmount, decimal rate,
        string currency, decimal amount, decimal tryEquivalent, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision,
        AuditContext? decisionAudit, decimal? approvedTryEquivalent, Guid? transactionId) =>
        new(id, tenantId, playerId, shiftId, target, network, txReference, cryptoAmount, rate, currency, amount, tryEquivalent, requestAudit, requestedAt,
            decision, decisionAudit, approvedTryEquivalent, transactionId);

    public bool IsSameRequest(Guid playerId, Guid shiftId, Instrument target, string network, string? txReference, decimal cryptoAmount, decimal rate, string currency) =>
        PlayerId == playerId && ShiftId == shiftId && Target == target && string.Equals(Network, network?.Trim(), StringComparison.OrdinalIgnoreCase)
        && string.Equals(TxReference, NormalizeReference(txReference), StringComparison.Ordinal) && CryptoAmount == cryptoAmount && Rate == rate
        && string.Equals(Currency, currency?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Müdür kararı. Onayda tavan, çekmece, TRY karşılığı (güncel kur) ve istenen kurun referans (piyasa) kurundan sapması yeniden okunur; oyuncu kısıtı çağıran tarafından onaydan önce okunur.
    /// Onaylanırsa chip/plak defteri döner (reddedilirse null).
    /// </summary>
    public Result<PlayerAccountTransaction?> Decide(
        PlayerAccount account, CashierShift? shift, bool approve, decimal currentTryEquivalent, decimal referenceRate, CryptoPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        if (account.PlayerId != PlayerId || account.TenantId != TenantId)
        {
            return FinanceErrors.CryptoPurchaseNotFound;
        }

        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        PlayerAccountTransaction? posted = null;
        if (approve)
        {
            if (policy.IsAboveCeiling(Currency, Amount))
            {
                return FinanceErrors.AmountAboveCeiling;
            }

            if (currentTryEquivalent <= 0m)
            {
                return FinanceErrors.RateUnavailable;
            }

            if (referenceRate <= 0m)
            {
                return FinanceErrors.RateUnavailable;
            }

            if (!policy.IsRateWithinTolerance(Rate, referenceRate))
            {
                return FinanceErrors.RateDeviation;
            }

            if (shift is null || shift.Id != ShiftId || shift.TenantId != TenantId)
            {
                return FinanceErrors.ShiftNotFound;
            }

            var txId = Guid.NewGuid();
            var result = account.Post(txId, AccountTransactionKind.CryptoPurchase, Target, Currency, Amount, shift, null, audit, at,
            [
                new(AccountHolder.Drawer, shift.Id, null, Target, Currency, -Amount),
                new(AccountHolder.Player, null, null, Target, Currency, Amount),
            ], ownerOnly: false);
            if (result.IsFailure)
            {
                return result.Error;
            }

            posted = result.Value;
            TransactionId = txId;
            ApprovedTryEquivalent = currentTryEquivalent;
        }

        Decision.Decide(audit.Actor, approve, at);
        DecisionAudit = audit;
        Record(approve ? CryptoChangeKind.Approved : CryptoChangeKind.Rejected, audit, at);
        return posted;
    }

    public void ClearPendingChanges() => _pending.Clear();

    private static bool IsValidCrypto(decimal value) => value > 0m && decimal.Round(value, CryptoDecimals) == value;

    private void Record(CryptoChangeKind kind, AuditContext audit, DateTimeOffset at) => _pending.Add(new CryptoChange(Guid.NewGuid(), kind, audit, at));
}
