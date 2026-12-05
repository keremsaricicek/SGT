using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.DirectComps;

/// <summary>ProposalId istemcinin idempotency anahtarıdır.</summary>
public sealed record ProposeCompPolicyCommand(
    TenantId TenantId, Guid ProposalId, decimal MaxPerComp, decimal ApprovalThreshold, decimal DailyUserLimit, AuditContext Audit);

/// <summary>Tesis comp ayarı değişikliği önerir (Spec 022 KK9).</summary>
public sealed class ProposeCompPolicyHandler(ICompPolicyStore policies, ILoyaltyUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProposeCompPolicyCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposeCompPolicyCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await policies.GetProposal(command.TenantId, command.ProposalId, ct) is { } existing)
        {
            var p = existing.Proposed;
            return p.MaxPerComp == command.MaxPerComp && p.ApprovalThreshold == command.ApprovalThreshold && p.DailyUserLimit == command.DailyUserLimit
                ? existing.Id
                : LoyaltyErrors.DuplicateRequestMismatch;
        }

        var proposal = CompPolicyProposal.Create(
            command.ProposalId, command.TenantId, command.MaxPerComp, command.ApprovalThreshold, command.DailyUserLimit,
            await policies.Current(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        policies.Add(proposal.Value);
        await unitOfWork.Commit(ct);
        return proposal.Value.Id;
    }
}

public sealed record DecideCompPolicyCommand(TenantId TenantId, Guid ProposalId, bool Approve, AuditContext Audit);

/// <summary>Öneriyi başka biri onaylar/reddeder; onayda yeni ayar geçerli olur.</summary>
public sealed class DecideCompPolicyHandler(ICompPolicyStore policies, ILoyaltyUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideCompPolicyCommand>
{
    public async Task<Result> Handle(DecideCompPolicyCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await policies.GetProposal(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return LoyaltyErrors.ProposalNotFound;
        }

        var result = proposal.Decide(await policies.Current(command.TenantId, ct), command.Approve, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        if (command.Approve)
        {
            policies.Apply(command.TenantId, proposal.Proposed);
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetCompPolicyQuery(TenantId TenantId);

public sealed record CompPolicyView(decimal MaxPerComp, decimal ApprovalThreshold, decimal DailyUserLimit);

public sealed class GetCompPolicyHandler(ICompPolicyStore policies) : IQueryHandler<GetCompPolicyQuery, CompPolicyView>
{
    public async Task<CompPolicyView> Handle(GetCompPolicyQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var p = await policies.Current(query.TenantId, ct);
        return new CompPolicyView(p.MaxPerComp, p.ApprovalThreshold, p.DailyUserLimit);
    }
}
