using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

/// <summary>
/// Ters kayıt talebi (dört göz, Spec 034 KK8). İkinci kişi onaylayınca <see cref="Journal.ReverseOf"/> ile ters kayıt yazılır.
/// EntryDate: ters kaydın tarihi (açık dönemde olmalı).
/// </summary>
public sealed class ReversalRequest
{
    private ReversalRequest(
        Guid id, TenantId tenantId, Guid journalId, DateOnly entryDate, AuditContext requestAudit, DateTimeOffset requestedAt,
        FourEyesDecision decision, AuditContext? decisionAudit, Guid? reversalJournalId)
    {
        Id = id;
        TenantId = tenantId;
        JournalId = journalId;
        EntryDate = entryDate;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
        ReversalJournalId = reversalJournalId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid JournalId { get; }

    public DateOnly EntryDate { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public Guid? ReversalJournalId { get; private set; }

    public static ReversalRequest Open(Guid id, TenantId tenantId, Guid journalId, DateOnly entryDate, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        return new ReversalRequest(id, tenantId, journalId, entryDate, audit, at, FourEyesDecision.Request(audit.Actor), null, null);
    }

    public static ReversalRequest Restore(
        Guid id, TenantId tenantId, Guid journalId, DateOnly entryDate, AuditContext requestAudit, DateTimeOffset requestedAt,
        FourEyesDecision decision, AuditContext? decisionAudit, Guid? reversalJournalId) =>
        new(id, tenantId, journalId, entryDate, requestAudit, requestedAt, decision, decisionAudit, reversalJournalId);

    public bool IsSameRequest(Guid journalId, DateOnly entryDate) => JournalId == journalId && EntryDate == entryDate;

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

    /// <summary>Onayda yazılan ters kaydın kimliğini bağlar.</summary>
    public void LinkReversal(Guid reversalJournalId) => ReversalJournalId = reversalJournalId;
}
