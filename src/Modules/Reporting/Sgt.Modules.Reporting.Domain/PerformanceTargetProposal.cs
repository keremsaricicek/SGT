using Sgt.BuildingBlocks;

namespace Sgt.Modules.Reporting.Domain;

public enum TargetPeriod
{
    Daily,
    Weekly,
}

/// <summary>WinTarget: casino sonucu en az hedef kadar olmalı; LossBudget: zarar en çok bütçe kadar olabilir.</summary>
public enum TargetKind
{
    WinTarget,
    LossBudget,
}

/// <summary>
/// Yönetici hedef/bütçe önerisi (Spec 030 KK7-KK8). Öneren ve onaylayan farklı kişidir (dört göz). Onaylanan öneri,
/// aynı (dönem, tür, para birimi) için yürürlükteki hedef olur: en son onaylanan geçerlidir.
/// </summary>
public sealed class PerformanceTargetProposal
{
    public const int MaxNoteLength = 1000;

    /// <summary>Hedef/bütçe üst sınırı (para biriminin ana birimi); veritabanı CHECK kısıtıyla aynıdır.</summary>
    public const decimal MaxAmount = 100_000_000m;

    private static readonly string[] Currencies = ["TRY", "EUR", "GBP", "USD"];

    private PerformanceTargetProposal(
        Guid id, TenantId tenantId, TargetPeriod period, TargetKind kind, string currency, decimal amount, string note,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        Period = period;
        Kind = kind;
        Currency = currency;
        Amount = amount;
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public TargetPeriod Period { get; }

    public TargetKind Kind { get; }

    public string Currency { get; }

    public decimal Amount { get; }

    public string Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static Result<PerformanceTargetProposal> Propose(
        Guid id, TenantId tenantId, TargetPeriod period, TargetKind kind, string? currency, decimal amount, string? note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!Enum.IsDefined(period) || !Enum.IsDefined(kind))
        {
            return ReportingErrors.InvalidTargetKind;
        }

        var code = currency?.Trim().ToUpperInvariant();
        if (code is null || !Currencies.Contains(code))
        {
            return ReportingErrors.UnsupportedCurrency;
        }

        if (amount <= 0m || amount > MaxAmount || decimal.Round(amount, 2) != amount)
        {
            return ReportingErrors.InvalidAmount;
        }

        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > MaxNoteLength)
        {
            return ReportingErrors.NoteRequired;
        }

        return new PerformanceTargetProposal(
            id, tenantId, period, kind, code, amount, note.Trim(), audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static PerformanceTargetProposal Restore(
        Guid id, TenantId tenantId, TargetPeriod period, TargetKind kind, string currency, decimal amount, string note,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, period, kind, currency, amount, note, requestAudit, requestedAt, decision, decisionAudit);

    /// <summary>Aynı istek anahtarıyla gelen isteğin ilk istekle aynı olup olmadığı.</summary>
    public bool IsSameRequest(TargetPeriod period, TargetKind kind, string? currency, decimal amount, string? note) =>
        Period == period && Kind == kind && Currency == currency?.Trim().ToUpperInvariant() && Amount == amount && Note == (note ?? string.Empty).Trim();

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        Decision.Decide(audit.Actor, approve, at);
        DecisionAudit = audit;
        return Result.Success();
    }
}
