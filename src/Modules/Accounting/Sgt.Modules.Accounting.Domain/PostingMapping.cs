using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

/// <summary>
/// Kaynak olay anahtarı → hesaplar eşlemesi (Spec 035 KK2). Vergi oranı yapılandırılır; kodda sabit oran yoktur.
/// Oran > 0 ise brüt tutar alacak tarafında net (ana hesap) + vergi (vergi hesabı) olarak bölünür.
/// </summary>
public sealed record PostingMapping(string SourceKey, string DebitAccount, string CreditAccount, decimal? TaxRatePercent, string? TaxAccount)
{
    public bool HasTax => TaxRatePercent is > 0;

    /// <summary>Negatif tutar tarafları çevirir. Vergi payı brüt − yuvarlanmış net olduğu için kayıt her zaman dengelidir.</summary>
    public Result<IReadOnlyList<JournalLineDraft>> Split(string currency, decimal amount)
    {
        if (amount == 0 || decimal.Round(amount, 2) != amount)
        {
            return AccountingErrors.InvalidAmount;
        }

        var gross = Math.Abs(amount);
        var sign = amount < 0 ? -1m : 1m;
        var lines = new List<JournalLineDraft> { new(DebitAccount, currency, sign * gross, null) };
        if (HasTax)
        {
            var net = Math.Round(gross / (1m + (TaxRatePercent!.Value / 100m)), 2, MidpointRounding.AwayFromZero);
            var tax = gross - net;
            lines.Add(new JournalLineDraft(CreditAccount, currency, -sign * net, null));
            if (tax != 0)
            {
                lines.Add(new JournalLineDraft(TaxAccount!, currency, -sign * tax, null));
            }
        }
        else
        {
            lines.Add(new JournalLineDraft(CreditAccount, currency, -sign * gross, null));
        }

        return lines;
    }
}

/// <summary>
/// Eşleme önerisi (dört göz, Spec 035 KK3). Onaylanan öneri, aynı kaynak anahtarı için yürürlükteki eşleme olur (en son onaylanan).
/// </summary>
public sealed class MappingProposal
{
    private MappingProposal(
        Guid id, TenantId tenantId, PostingMapping mapping, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        Mapping = mapping;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public PostingMapping Mapping { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static Result<MappingProposal> Propose(
        Guid id, TenantId tenantId, string? sourceKey, string? debitAccount, string? creditAccount, decimal? taxRatePercent, string? taxAccount, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (string.IsNullOrWhiteSpace(sourceKey))
        {
            return AccountingErrors.UnknownSourceKey;
        }

        if (!Account.IsValidCode(debitAccount?.Trim()) || !Account.IsValidCode(creditAccount?.Trim()))
        {
            return AccountingErrors.InvalidAccountCode;
        }

        var tax = taxAccount?.Trim();
        if (taxRatePercent is < 0 or > 100 || (taxRatePercent is > 0 && !Account.IsValidCode(tax)))
        {
            return AccountingErrors.InvalidTaxRate;
        }

        if (debitAccount!.Trim() == creditAccount!.Trim())
        {
            return AccountingErrors.MappingAccountsSame;
        }

        var mapping = new PostingMapping(sourceKey.Trim(), debitAccount.Trim(), creditAccount.Trim(), taxRatePercent, taxRatePercent is > 0 ? tax : null);
        return new MappingProposal(id, tenantId, mapping, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static MappingProposal Restore(
        Guid id, TenantId tenantId, PostingMapping mapping, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, mapping, requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameRequest(PostingMapping other) => Mapping == other;

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return decided;
    }
}
