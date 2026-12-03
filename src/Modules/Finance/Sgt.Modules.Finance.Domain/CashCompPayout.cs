using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Loyalty'nin onayladığı nakit/cashback comp'un Finance'teki bekleyen ödeme kaydı (durum: Pending; ödendi geçişi sonraki iş) (Spec 022 KK5, Veri/Finans denetimi F1).
/// Değişmez kayıt: kimliği comp kimliğidir (tekrar tüketim aynı kaydı üretir). Kasadan fiilî ödeme (vardiya + çekmece hareketi)
/// ayrı bir kasa işlemidir; bu kayıt, ödenmemiş comp yükümlülüğünün tek kaynağıdır.
/// </summary>
public sealed class CashCompPayout
{
    private CashCompPayout(
        TenantId tenantId, Guid compId, Guid playerId, string kind, Money amount, decimal tryRate, decimal tryAmount, Guid? approvedBy,
        AuditContext audit, DateTimeOffset grantedAt, DateTimeOffset receivedAt)
    {
        TenantId = tenantId;
        CompId = compId;
        PlayerId = playerId;
        Kind = kind;
        Amount = amount;
        TryRate = tryRate;
        TryAmount = tryAmount;
        ApprovedBy = approvedBy;
        Audit = audit;
        GrantedAt = grantedAt;
        ReceivedAt = receivedAt;
    }

    public TenantId TenantId { get; }

    public Guid CompId { get; }

    public Guid PlayerId { get; }

    /// <summary>Cashback veya Cash.</summary>
    public string Kind { get; }

    public Money Amount { get; }

    public decimal TryRate { get; }

    public decimal TryAmount { get; }

    public Guid? ApprovedBy { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset GrantedAt { get; }

    public DateTimeOffset ReceivedAt { get; }

    public static Result<CashCompPayout> Receive(
        TenantId tenantId, Guid compId, Guid playerId, string kind, decimal amount, string currency, decimal tryRate, decimal tryAmount,
        Guid? approvedBy, AuditContext audit, DateTimeOffset grantedAt, DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!SupportedCurrencies.IsSupported(currency))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (kind is not ("Cashback" or "Cash") || amount <= 0 || decimal.Round(amount, 2) != amount || tryRate <= 0 || tryAmount <= 0)
        {
            return FinanceErrors.InvalidAmount;
        }

        return new CashCompPayout(tenantId, compId, playerId, kind, Money.Of(amount, currency), tryRate, tryAmount, approvedBy, audit, grantedAt, receivedAt);
    }

    public static CashCompPayout Restore(
        TenantId tenantId, Guid compId, Guid playerId, string kind, Money amount, decimal tryRate, decimal tryAmount, Guid? approvedBy,
        AuditContext audit, DateTimeOffset grantedAt, DateTimeOffset receivedAt) =>
        new(tenantId, compId, playerId, kind, amount, tryRate, tryAmount, approvedBy, audit, grantedAt, receivedAt);
}
