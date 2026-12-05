using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Contracts;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Application.Actions;

/// <summary>Öneri olaylarını outbox'a yazar (denetime düşer; Spec 049 KK5).</summary>
public sealed class ActionEvents(IAssistantOutbox outbox, IClock clock)
{
    public void Changed(ActionProposal proposal, string kind, AuditContext audit)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        outbox.Add(new AssistantActionChangedV1(Guid.NewGuid(), audit.CorrelationId, clock.UtcNow, proposal.TenantId, audit, proposal.Id, proposal.Kind, kind));
    }
}

public sealed record ConfirmActionCommand(TenantId TenantId, Guid ProposalId, AuditContext Audit);

/// <summary>
/// Öneriyi onaylar ve normal komut yoluyla yürütür (Spec 049 KK3-KK5): yalnız öneren kullanıcı, işlemin kendi yetkisiyle; süre ve durum yeniden doğrulanır;
/// aynı öneri ikinci kez çalışmaz (durum + eşzamanlılık). Öneri durumu, işlem ve denetim tek transaction'dadır.
/// </summary>
public sealed class ConfirmActionHandler(
    IProposalRepository proposals, ActionRegistry actions, IPermissionChecker permissions, ActionEvents events, IAssistantUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ConfirmActionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ConfirmActionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await proposals.Get(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return AssistantErrors.ProposalNotFound;
        }

        var now = clock.UtcNow;
        var by = command.Audit.Actor;
        var can = proposal.CanResolve(by, now);
        if (can.IsFailure)
        {
            return can.Error;
        }

        var executor = actions.Find(proposal.Kind);
        if (executor is null)
        {
            return AssistantErrors.UnknownActionKind;
        }

        if (!await permissions.HasPermission(command.TenantId, by, executor.RequiredPermission, ct))
        {
            return ProposalService.PermissionDenied;
        }

        proposal.Confirm(by, now);
        var executed = executor.Validate(proposal.Parameters).IsFailure
            ? Result.Failure<Guid>(AssistantErrors.InvalidActionParameters)
            : await executor.Execute(new ActionExecution(command.TenantId, proposal.Id, proposal.Parameters, command.Audit), ct);
        if (executed.IsFailure)
        {
            proposal.MarkFailed(executed.Error.Code, now);
            proposals.SaveResolution(proposal);
            events.Changed(proposal, "Failed", command.Audit);
            await unitOfWork.Commit(ct);
            return executed.Error;
        }

        proposals.SaveResolution(proposal);
        events.Changed(proposal, "Confirmed", command.Audit);
        await unitOfWork.Commit(ct);
        return executed.Value;
    }
}

public sealed record CancelActionCommand(TenantId TenantId, Guid ProposalId, AuditContext Audit);

public sealed class CancelActionHandler(IProposalRepository proposals, ActionEvents events, IAssistantUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CancelActionCommand>
{
    public async Task<Result> Handle(CancelActionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await proposals.Get(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return AssistantErrors.ProposalNotFound;
        }

        var cancelled = proposal.Cancel(command.Audit.Actor, clock.UtcNow);
        if (cancelled.IsFailure)
        {
            return cancelled;
        }

        proposals.SaveResolution(proposal);
        events.Changed(proposal, "Cancelled", command.Audit);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
