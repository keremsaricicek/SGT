using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

public enum HandpayKind
{
    /// <summary>Makinenin kendi ödeyemediği jackpot.</summary>
    Jackpot,

    /// <summary>Kredinin kasadan iptal ödemesi (cancel credit).</summary>
    CancelCredit,
}

/// <summary>Pending: onay bekliyor. Approved: Finance ödemesi bekliyor. Rejected: kapandı. Paid: kasadan ödendi (Finance olayıyla).</summary>
public enum HandpayStatus
{
    Pending,
    Approved,
    Rejected,
    Paid,
}

/// <summary>
/// El ödemesi (handpay/jackpot): kayıt → dört göz onayı → Finance kasa ödemesi. Kaydeden onaylayamaz. Vergi kesintisi oranı kayıt başına verilir
/// (0 = kapalı); kesinti en yakına (0,5 yukarı) yuvarlanır, net tutar sıfırdan büyük olmalıdır. Onaydan sonra tutarlar değişmez.
/// Kişisel veri yoktur; oyuncu yalnız kimlikle bağlanır.
/// </summary>
public sealed class Handpay
{
    public const decimal MaxAmount = 1_000_000_000_000m;

    private Handpay(
        Guid id, TenantId tenantId, string assetNumber, HandpayKind kind, Money gross, decimal taxPercent, decimal taxAmount, Guid? playerId,
        DateTimeOffset occurredAt, string note, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit,
        DateTimeOffset? paidAt)
    {
        Id = id;
        TenantId = tenantId;
        AssetNumber = assetNumber;
        Kind = kind;
        Gross = gross;
        TaxPercent = taxPercent;
        TaxAmount = taxAmount;
        PlayerId = playerId;
        OccurredAt = occurredAt;
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
        PaidAt = paidAt;
    }

    /// <summary>İstemci idempotency anahtarı.</summary>
    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string AssetNumber { get; }

    public HandpayKind Kind { get; }

    public Money Gross { get; }

    public decimal TaxPercent { get; }

    public decimal TaxAmount { get; }

    public Money Net => Money.Of(Gross.Amount - TaxAmount, Gross.Currency);

    public Guid? PlayerId { get; }

    public DateTimeOffset OccurredAt { get; }

    public string Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public HandpayStatus Status => PaidAt is not null ? HandpayStatus.Paid : Decision.Status switch
    {
        DecisionStatus.Approved => HandpayStatus.Approved,
        DecisionStatus.Rejected => HandpayStatus.Rejected,
        _ => HandpayStatus.Pending,
    };

    public static Result<Handpay> Request(
        Guid id, TenantId tenantId, string assetNumber, HandpayKind kind, decimal amount, string currency, decimal taxPercent, Guid? playerId,
        DateTimeOffset occurredAt, string note, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var asset = (assetNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (id == Guid.Empty || asset.Length is < 1 or > 30 || !asset.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') || !Enum.IsDefined(kind)
            || !SupportedCurrencies.IsSupported(currency) || amount <= 0 || amount >= MaxAmount || decimal.Round(amount, 2) != amount
            || string.IsNullOrWhiteSpace(note) || note.Trim().Length > SlotErrors.MaxNoteLength)
        {
            return SlotErrors.InvalidHandpay;
        }

        var window = MeterReadingWindow.Check(occurredAt, now);
        if (window.IsFailure)
        {
            return window.Error;
        }

        if (taxPercent is < 0 or >= 100 || decimal.Round(taxPercent, 2) != taxPercent)
        {
            return SlotErrors.InvalidTaxPercent;
        }

        var tax = decimal.Round(amount * taxPercent / 100m, 2, MidpointRounding.AwayFromZero);
        if (amount - tax <= 0)
        {
            return SlotErrors.InvalidTaxPercent;
        }

        return new Handpay(
            id, tenantId, asset, kind, Money.Of(amount, currency.Trim()), taxPercent, tax, playerId, occurredAt, note.Trim(), audit, now,
            FourEyesDecision.Request(audit.Actor), null, null);
    }

    public static Handpay Restore(
        Guid id, TenantId tenantId, string assetNumber, HandpayKind kind, Money gross, decimal taxPercent, decimal taxAmount, Guid? playerId,
        DateTimeOffset occurredAt, string note, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit,
        DateTimeOffset? paidAt) =>
        new(id, tenantId, assetNumber, kind, gross, taxPercent, taxAmount, playerId, occurredAt, note, requestAudit, requestedAt, decision, decisionAudit, paidAt);

    public Result Decide(AuditContext audit, bool approve, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var result = Decision.Decide(audit.Actor, approve, at);
        if (result.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return result;
    }

    /// <summary>Finance ödemesi tamamlandı (olayla); tekrar teslimat etkisizdir.</summary>
    public Result MarkPaid(DateTimeOffset at)
    {
        if (PaidAt is not null)
        {
            return Result.Success();
        }

        if (Decision.Status != DecisionStatus.Approved)
        {
            return SlotErrors.HandpayNotApproved;
        }

        PaidAt = at;
        return Result.Success();
    }
}
