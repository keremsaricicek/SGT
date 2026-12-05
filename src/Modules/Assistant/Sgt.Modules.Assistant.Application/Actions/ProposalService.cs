using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Contracts;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Application.Actions;

/// <summary>
/// Model bir işlem önerdiğinde öneri kaydını oluşturur (Spec 049 KK1-KK2, KK5). Öneri hiçbir şeyi yürütmez; beyaz liste dışı ve
/// para hareketi türleri reddedilir; kullanıcı işlemin kendi yetkisine sahip değilse öneri yapılmaz.
/// </summary>
public sealed class ProposalService(ActionRegistry actions, IPermissionChecker permissions, IProposalRepository proposals, IAssistantOutbox outbox, IClock clock)
{
    public const int MaxParameters = 10;
    public const int MaxParameterLength = 500;

    public async Task<Result<ActionProposal>> Propose(TenantId tenantId, Guid sessionId, AuditContext audit, ProposeActionStep step, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(step);
        if (ActionKinds.Check(step.ActionKind) is { } kindError)
        {
            return kindError;
        }

        var executor = actions.Find(step.ActionKind);
        if (executor is null)
        {
            return AssistantErrors.UnknownActionKind;
        }

        if (step.Parameters.Count > MaxParameters || step.Parameters.Any(p => p.Key.Length > 50 || p.Value.Length > MaxParameterLength))
        {
            return AssistantErrors.InvalidActionParameters;
        }

        var valid = executor.Validate(step.Parameters);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (!await permissions.HasPermission(tenantId, audit.Actor, executor.RequiredPermission, ct))
        {
            return PermissionDenied;
        }

        var at = clock.UtcNow;
        var proposal = ActionProposal.Propose(Guid.NewGuid(), tenantId, sessionId, step.ActionKind, step.Parameters, audit.Actor, at);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        proposals.Add(proposal.Value);
        outbox.Add(new AssistantActionChangedV1(Guid.NewGuid(), audit.CorrelationId, at, tenantId, audit, proposal.Value.Id, step.ActionKind, "Proposed"));
        return proposal.Value;
    }

    public static readonly Error PermissionDenied = new("Assistant.PermissionDenied", "Bu işlem için yetkiniz yok.", ErrorKind.Forbidden);
}
