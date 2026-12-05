using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Rules;

/// <summary>Durum süzgeci: Pending (varsayılan), Approved, Rejected veya All; imleç (BeforeAt, BeforeId) = son görülen öneri.</summary>
public sealed record ListRuleProposalsQuery(TenantId TenantId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record ListCompPolicyProposalsQuery(TenantId TenantId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record RuleProposalView(
    Guid ProposalId, int BaseVersion, decimal TryPerPoint, long MinRedeemPoints, long MaxRedeemPoints, long SilverFrom, long GoldFrom, long PlatinumFrom, int ExpiryMonths,
    string Status, DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public sealed record RuleProposalPage(IReadOnlyList<RuleProposalView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed record CompPolicyProposalView(
    Guid ProposalId, decimal MaxPerComp, decimal ApprovalThreshold, decimal DailyUserLimit,
    string Status, DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public sealed record CompPolicyProposalPage(IReadOnlyList<CompPolicyProposalView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

internal static class ProposalListing
{
    public const int MaxTake = 100;

    public static readonly Error InvalidStatus = new("Loyalty.InvalidStatusFilter", "Durum Pending, Approved, Rejected veya All olmalıdır.", ErrorKind.Validation);

    public static Result<ProposalPageRequest> Parse(string? statusText, DateTimeOffset? beforeAt, Guid? beforeId, int take)
    {
        DecisionStatus? status = DecisionStatus.Pending;
        if (!string.IsNullOrWhiteSpace(statusText))
        {
            if (string.Equals(statusText, "All", StringComparison.OrdinalIgnoreCase))
            {
                status = null;
            }
            else if (Enum.TryParse<DecisionStatus>(statusText, true, out var parsed) && Enum.IsDefined(parsed))
            {
                status = parsed;
            }
            else
            {
                return InvalidStatus;
            }
        }

        return new ProposalPageRequest(status, beforeAt, beforeId, Math.Clamp(take <= 0 ? 50 : take, 1, MaxTake));
    }
}

/// <summary>Kural seti önerileri (Spec 025): karar formunda kimlik yazmak yerine seçmek için; kiracı kapsamlı, sayfalı.</summary>
public sealed class ListRuleProposalsHandler(IProposalReader reader) : IQueryHandler<ListRuleProposalsQuery, Result<RuleProposalPage>>
{
    public async Task<Result<RuleProposalPage>> Handle(ListRuleProposalsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var request = ProposalListing.Parse(query.Status, query.BeforeAt, query.BeforeId, query.Take);
        if (request.IsFailure)
        {
            return request.Error;
        }

        var take = request.Value.Take;
        var rows = await reader.ListRules(query.TenantId, request.Value, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new RuleProposalPage(page, more ? page[^1].RequestedAt : null, more ? page[^1].ProposalId : null);
    }
}

public sealed class ListCompPolicyProposalsHandler(IProposalReader reader) : IQueryHandler<ListCompPolicyProposalsQuery, Result<CompPolicyProposalPage>>
{
    public async Task<Result<CompPolicyProposalPage>> Handle(ListCompPolicyProposalsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var request = ProposalListing.Parse(query.Status, query.BeforeAt, query.BeforeId, query.Take);
        if (request.IsFailure)
        {
            return request.Error;
        }

        var take = request.Value.Take;
        var rows = await reader.ListCompPolicies(query.TenantId, request.Value, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new CompPolicyProposalPage(page, more ? page[^1].RequestedAt : null, more ? page[^1].ProposalId : null);
    }
}
