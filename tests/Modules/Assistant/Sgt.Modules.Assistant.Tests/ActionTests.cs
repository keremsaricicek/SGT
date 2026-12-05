using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application;
using Sgt.Modules.Assistant.Application.Actions;
using Sgt.Modules.Assistant.Application.Chat;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Application.Stays;
using Sgt.Modules.Assistant.Contracts;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Tests;

/// <summary>Spec 049: onaylı işlem. Asistan önerir, kullanıcı onaylar, normal komut yolu yürütür.</summary>
public sealed class ActionTests
{
    private static async Task<(World W, Guid ProposalId)> Proposed(bool grantCreate = true)
    {
        var w = new World();
        w.Permissions.Grant(w.Alice, "assistant.stay_requests:create");
        if (!grantCreate)
        {
            w = new World();
        }

        var player = w.NewPlayer();
        var model = new ScriptedModel(_ => new ProposeActionStep(ActionKinds.StayRequestCreate, ChatTests.StayParams(player), "Oyuncu için 20-22 Aralık konaklama talebi açılsın."));
        var reply = await w.Ask(model).Handle(new AskAssistantCommand(World.Tenant, null, "konaklama talebi aç", World.Audit(w.Alice)), default);
        return (w, reply.Value.Proposal?.Id ?? Guid.Empty);
    }

    [Fact]
    public async Task KK1_proposal_does_nothing_by_itself_and_is_audited()
    {
        var (w, id) = await Proposed();

        Assert.NotEqual(Guid.Empty, id);
        Assert.Empty(w.Stays.Items);
        Assert.Contains(w.Outbox.Events.OfType<AssistantActionChangedV1>(), e => e.Kind == "Proposed" && e.Audit.Actor == w.Alice);
    }

    [Fact]
    public async Task KK1_user_without_the_actions_own_permission_gets_no_proposal()
    {
        var (w, id) = await Proposed(grantCreate: false);

        Assert.Equal(Guid.Empty, id);
        Assert.Empty(w.Proposals.Items);
    }

    [Theory]
    [InlineData("cage.cash_out")]
    [InlineData("chip.sell")]
    [InlineData("loyalty.points_to_cash")]
    [InlineData("comp_payout.pay")]
    [InlineData("marker.issue")]
    public async Task KK2_money_action_kinds_can_never_be_proposed(string kind)
    {
        var w = new World();
        w.Permissions.Grant(w.Alice, "cage.cash:cash_out");
        var model = new ScriptedModel(_ => new ProposeActionStep(kind, new Dictionary<string, string>(), "para çek"));
        var reply = await w.Ask(model).Handle(new AskAssistantCommand(World.Tenant, null, "para ver", World.Audit(w.Alice)), default);

        Assert.Equal(AssistantErrors.MoneyActionForbidden.Message, reply.Value.Text);
        Assert.Null(reply.Value.Proposal);
        Assert.Empty(w.Proposals.Items);
        Assert.Equal(AssistantErrors.MoneyActionForbidden, ActionProposal.Propose(Guid.NewGuid(), World.Tenant, Guid.NewGuid(), kind, new Dictionary<string, string>(), w.Alice, World.Now).Error);
    }

    [Fact]
    public void KK2_unknown_kind_is_refused_and_registry_rejects_money_executors()
    {
        Assert.Equal(AssistantErrors.UnknownActionKind, ActionProposal.Propose(Guid.NewGuid(), World.Tenant, Guid.NewGuid(), "guest.delete", new Dictionary<string, string>(), UserId.New(), World.Now).Error);
        Assert.Throws<InvalidOperationException>(() => new ActionRegistry([new MoneyExecutor()]));
    }

    [Fact]
    public async Task KK3_only_the_proposer_can_confirm_and_confirming_executes_through_the_normal_command_path()
    {
        var (w, id) = await Proposed();
        w.Permissions.Grant(w.Bob, "assistant.stay_requests:create");

        var byBob = await w.Confirm.Handle(new ConfirmActionCommand(World.Tenant, id, World.Audit(w.Bob)), default);
        Assert.Equal(AssistantErrors.NotProposer, byBob.Error);
        Assert.Empty(w.Stays.Items);

        var ok = await w.Confirm.Handle(new ConfirmActionCommand(World.Tenant, id, World.Audit(w.Alice)), default);
        var stay = Assert.Single(w.Stays.Items.Values);
        Assert.Equal(stay.Id, ok.Value);
        Assert.Equal(id, stay.Id);
        Assert.True(stay.ViaAssistant);
        Assert.Equal(w.Alice, stay.RequestAudit.Actor);
        Assert.Equal(ProposalStatus.Confirmed, w.Proposals.Items[id].Status);
        Assert.Contains(w.Outbox.Events.OfType<AssistantActionChangedV1>(), e => e.Kind == "Confirmed");
        var changed = w.Outbox.Events.OfType<StayRequestChangedV1>().Single();
        Assert.StartsWith("Asistan aracılığıyla", changed.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KK3_confirm_requires_the_actions_permission_at_confirm_time()
    {
        var (w, id) = await Proposed();
        w.Permissions.Grant(w.Alice); // yetkiler sonradan alınmış gibi: yeni yetki denetimi
        var revoked = new World();
        var proposal = ActionProposal.Propose(id, World.Tenant, Guid.NewGuid(), ActionKinds.StayRequestCreate, ChatTests.StayParams(revoked.NewPlayer()), revoked.Alice, World.Now).Value;
        revoked.Proposals.Add(proposal);

        var result = await revoked.Confirm.Handle(new ConfirmActionCommand(World.Tenant, id, World.Audit(revoked.Alice)), default);

        Assert.Equal(ProposalService.PermissionDenied, result.Error);
        Assert.Empty(revoked.Stays.Items);
        Assert.Equal(ProposalStatus.Pending, proposal.Status);
    }

    [Fact]
    public async Task KK4_confirm_is_one_shot_and_expired_or_cancelled_proposals_do_not_run()
    {
        var (w, id) = await Proposed();
        var confirm = w.Confirm;
        Assert.True((await confirm.Handle(new ConfirmActionCommand(World.Tenant, id, World.Audit(w.Alice)), default)).IsSuccess);
        Assert.Equal(AssistantErrors.ProposalNotPending, (await confirm.Handle(new ConfirmActionCommand(World.Tenant, id, World.Audit(w.Alice)), default)).Error);
        Assert.Single(w.Stays.Items);

        var (w2, id2) = await Proposed();
        w2.Clock.Advance(ActionProposal.TimeToLive);
        Assert.Equal(AssistantErrors.ProposalExpired, (await w2.Confirm.Handle(new ConfirmActionCommand(World.Tenant, id2, World.Audit(w2.Alice)), default)).Error);
        Assert.Empty(w2.Stays.Items);

        var (w3, id3) = await Proposed();
        var cancel = new CancelActionHandler(w3.Proposals, new ActionEvents(w3.Outbox, w3.Clock), w3.Uow, w3.Clock);
        Assert.Equal(AssistantErrors.NotProposer, (await cancel.Handle(new CancelActionCommand(World.Tenant, id3, World.Audit(w3.Bob)), default)).Error);
        Assert.True((await cancel.Handle(new CancelActionCommand(World.Tenant, id3, World.Audit(w3.Alice)), default)).IsSuccess);
        Assert.Equal(AssistantErrors.ProposalNotPending, (await w3.Confirm.Handle(new ConfirmActionCommand(World.Tenant, id3, World.Audit(w3.Alice)), default)).Error);
        Assert.Empty(w3.Stays.Items);
    }

    [Fact]
    public async Task KK5_failed_execution_is_recorded_with_audit_and_creates_nothing()
    {
        var (w, id) = await Proposed();
        foreach (var p in w.Players.Players.Keys.ToList())
        {
            w.Players.Players[p] = w.Players.Players[p] with { IsRestricted = true };
        }

        var result = await w.Confirm.Handle(new ConfirmActionCommand(World.Tenant, id, World.Audit(w.Alice)), default);

        Assert.Equal(AssistantErrors.PlayerRestricted, result.Error);
        Assert.Empty(w.Stays.Items);
        Assert.Equal(ProposalStatus.Failed, w.Proposals.Items[id].Status);
        Assert.Contains(w.Outbox.Events.OfType<AssistantActionChangedV1>(), e => e.Kind == "Failed");
        Assert.DoesNotContain(w.Outbox.Events, e => e is StayRequestChangedV1);
    }

    private sealed class MoneyExecutor : IActionExecutor
    {
        public string Kind => "cage.cash_out";

        public string RequiredPermission => "cage.cash:cash_out";

        public Result Validate(IReadOnlyDictionary<string, string> parameters) => Result.Success();

        public Task<Result<Guid>> Execute(ActionExecution execution, CancellationToken ct) => Task.FromResult(Result.Success(Guid.NewGuid()));
    }
}
