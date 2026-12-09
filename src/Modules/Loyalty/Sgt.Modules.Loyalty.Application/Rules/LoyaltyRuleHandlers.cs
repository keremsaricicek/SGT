using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Rules;

/// <summary>ProposalId istemcinin idempotency anahtarıdır.</summary>
public sealed record ProposeLoyaltyRulesCommand(
    TenantId TenantId, Guid ProposalId, decimal TryPerPoint, long MinRedeemPoints, long MaxRedeemPoints,
    long SilverFrom, long GoldFrom, long PlatinumFrom, int ExpiryMonths, AuditContext Audit);

/// <summary>Kural seti değişikliği önerir (Spec 025 KK1).</summary>
public sealed class ProposeLoyaltyRulesHandler(ILoyaltyRuleStore rules, ILoyaltyUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProposeLoyaltyRulesCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposeLoyaltyRulesCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposed = LoyaltyRules.Create(
            command.TryPerPoint, command.MinRedeemPoints, command.MaxRedeemPoints,
            new TierThresholds(command.SilverFrom, command.GoldFrom, command.PlatinumFrom), command.ExpiryMonths);
        if (proposed.IsFailure)
        {
            return proposed.Error;
        }

        if (await rules.GetProposal(command.TenantId, command.ProposalId, ct) is { } existing)
        {
            return existing.Proposed.SameContent(proposed.Value) ? existing.Id : LoyaltyErrors.DuplicateRequestMismatch;
        }

        var proposal = LoyaltyRulesProposal.Create(
            command.ProposalId, command.TenantId, proposed.Value, await rules.Current(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        rules.Add(proposal.Value);
        await unitOfWork.Commit(ct);
        return proposal.Value.Id;
    }
}

public sealed record DecideLoyaltyRulesCommand(TenantId TenantId, Guid ProposalId, bool Approve, AuditContext Audit);

/// <summary>Öneriyi başka biri onaylar/reddeder; onay yeni sürüm olarak yayımlanır (KK1–KK2).</summary>
public sealed class DecideLoyaltyRulesHandler(ILoyaltyRuleStore rules, ILoyaltyUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideLoyaltyRulesCommand>
{
    public async Task<Result> Handle(DecideLoyaltyRulesCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await rules.GetProposal(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return LoyaltyErrors.ProposalNotFound;
        }

        var current = await rules.Current(command.TenantId, ct);
        var now = clock.UtcNow;
        var result = proposal.Decide(current, command.Approve, command.Audit, now);
        if (result.IsFailure)
        {
            return result;
        }

        if (command.Approve)
        {
            rules.Publish(command.TenantId, proposal.Proposed, current.Version + 1, proposal.Id, command.Audit.Actor, now);
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetLoyaltyRulesQuery(TenantId TenantId);

public sealed record LoyaltyRulesView(
    int Version, decimal TryPerPoint, long MinRedeemPoints, long MaxRedeemPoints, long SilverFrom, long GoldFrom, long PlatinumFrom, int ExpiryMonths);

public sealed class GetLoyaltyRulesHandler(ILoyaltyRuleStore rules) : IQueryHandler<GetLoyaltyRulesQuery, LoyaltyRulesView>
{
    public async Task<LoyaltyRulesView> Handle(GetLoyaltyRulesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var r = await rules.Current(query.TenantId, ct);
        return new LoyaltyRulesView(r.Version, r.TryPerPoint, r.MinRedeemPoints, r.MaxRedeemPoints, r.Tiers.Silver, r.Tiers.Gold, r.Tiers.Platinum, r.ExpiryMonths);
    }
}
