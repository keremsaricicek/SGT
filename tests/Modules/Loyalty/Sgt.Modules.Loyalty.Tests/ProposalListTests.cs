using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Application.Rules;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Tests;

public sealed class ProposalListTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    [Fact]
    public async Task Default_Is_Pending_Take_Clamped_And_Cursor_Returned()
    {
        var reader = new FakeReader(5);
        var page = (await new ListRuleProposalsHandler(reader).Handle(new ListRuleProposalsQuery(Tenant, null, null, null, 2), default)).Value;
        Assert.Equal(DecisionStatus.Pending, reader.Last!.Status);
        Assert.Equal(2, page.Items.Count);
        Assert.NotNull(page.NextBeforeId);

        await new ListCompPolicyProposalsHandler(reader).Handle(new ListCompPolicyProposalsQuery(Tenant, "all", null, null, 100_000), default);
        Assert.Null(reader.Last!.Status);
        Assert.Equal(100, reader.Last.Take);
    }

    [Fact]
    public async Task Unknown_Status_Is_Rejected()
    {
        var result = await new ListRuleProposalsHandler(new FakeReader(0)).Handle(new ListRuleProposalsQuery(Tenant, "x", null, null, 10), default);
        Assert.True(result.IsFailure);
    }

    private sealed class FakeReader(int count) : IProposalReader
    {
        public ProposalPageRequest? Last { get; private set; }

        public Task<IReadOnlyList<RuleProposalView>> ListRules(TenantId tenantId, ProposalPageRequest page, CancellationToken ct)
        {
            Last = page;
            return Task.FromResult<IReadOnlyList<RuleProposalView>>(Enumerable.Range(0, Math.Min(count, page.Take + 1))
                .Select(i => new RuleProposalView(Guid.NewGuid(), 0, 1m, 1, 2, 3, 4, 5, 12, "Pending", DateTimeOffset.UnixEpoch.AddHours(-i), Guid.NewGuid(), null, null)).ToList());
        }

        public Task<IReadOnlyList<CompPolicyProposalView>> ListCompPolicies(TenantId tenantId, ProposalPageRequest page, CancellationToken ct)
        {
            Last = page;
            return Task.FromResult<IReadOnlyList<CompPolicyProposalView>>([]);
        }
    }
}
