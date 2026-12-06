using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Domain;

/// <summary>
/// Kapalı adisyon ödemesi için düzeltme talebi (dört göz, Spec 053 KK2). Kapalı adisyon ve ödemesi DEĞİŞMEZ; onaylanan talep, orijinal ödemeye bağlı
/// tek seferlik ters kayıttır (aynı tutar ve ödeme türü). Bu sürümde yalnız <see cref="PaymentMethod.Comp"/> düzeltilebilir: nakit iadesi kasa/vardiya akışından,
/// oda hesabı ise otel folio düzeltmesinden/reddinden geçer (çifte ters kayıt olmasın).
/// </summary>
public sealed class PaymentCorrection
{
    private PaymentCorrection(
        Guid id, TenantId tenantId, Guid tabId, TabPayment payment, string note, FourEyesDecision decision, DateTimeOffset requestedAt, AuditContext requestAudit, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        TabId = tabId;
        Payment = payment;
        Note = note;
        Decision = decision;
        RequestedAt = requestedAt;
        RequestAudit = requestAudit;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid TabId { get; }

    /// <summary>Düzeltilen ödemenin istek anındaki görüntüsü (tür, tutar, oyuncu): ters kayıt aynı değerle yazılır.</summary>
    public TabPayment Payment { get; }

    public Guid PaymentId => Payment.Id;

    /// <summary>Serbest metin: kişisel/sağlık verisi yazılmaz.</summary>
    public string Note { get; }

    public FourEyesDecision Decision { get; }

    public DateTimeOffset RequestedAt { get; }

    public AuditContext RequestAudit { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static bool IsCorrectable(PaymentMethod method) => method == PaymentMethod.Comp;

    public static Result<PaymentCorrection> Request(Guid id, Tab tab, Guid paymentId, string? note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(audit);
        if (tab.IsOpen)
        {
            return FbErrors.TabNotClosed;
        }

        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500)
        {
            return FbErrors.NoteRequired;
        }

        var payment = tab.Payments.FirstOrDefault(p => p.Id == paymentId);
        if (payment is null)
        {
            return FbErrors.PaymentNotFound;
        }

        return IsCorrectable(payment.Method)
            ? new PaymentCorrection(id, tab.TenantId, tab.Id, payment, note.Trim(), FourEyesDecision.Request(audit.Actor), at, audit, null)
            : FbErrors.PaymentNotCorrectable;
    }

    public static PaymentCorrection Restore(
        Guid id, TenantId tenantId, Guid tabId, TabPayment payment, string note, FourEyesDecision decision, DateTimeOffset requestedAt, AuditContext requestAudit, AuditContext? decisionAudit) =>
        new(id, tenantId, tabId, payment, note, decision, requestedAt, requestAudit, decisionAudit);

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
