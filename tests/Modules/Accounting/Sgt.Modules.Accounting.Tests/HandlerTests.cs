using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application;
using Sgt.Modules.Accounting.Application.Journals;
using Sgt.Modules.Accounting.Application.Mapping;
using Sgt.Modules.Accounting.Application.Periods;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Contracts;
using Sgt.Modules.Accounting.Domain;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;

namespace Sgt.Modules.Accounting.Tests;

/// <summary>Tüm bağımlılıkları sahte (bellek) olan test düzeneği.</summary>
internal sealed class World
{
    public FakeAccounts Accounts { get; } = new();
    public FakeJournals Journals { get; } = new();
    public FakePeriods Periods { get; } = new();
    public FakeReopenings Reopenings { get; }
    public FakeReversals Reversals { get; } = new();
    public FakeMappings Mappings { get; } = new();
    public FakeSuspense Suspense { get; } = new();
    public FakeOutbox Outbox { get; } = new();
    public FakeInbox Inbox { get; } = new();
    public FakeRates Rates { get; } = new();
    public FakeUnitOfWork Uow { get; } = new();
    public FixedClock Clock { get; } = new();

    public World()
    {
        Reopenings = new FakeReopenings(Periods);
        Accounts.Seed(("100", AccountKind.Asset), ("120", AccountKind.Asset), ("391", AccountKind.Liability), ("600", AccountKind.Income), ("770", AccountKind.Expense));
    }

    public DeterministicIds Ids { get; } = new(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

    public JournalPoster Poster => new(Periods, Rates, Journals, Outbox, Clock);

    public AccountValidator Validator => new(Accounts);

    public SuspenseRecorder Recorder => new(Suspense, Outbox, Clock, Ids);

    public AutoPoster Auto => new(Mappings, Validator, Poster, Recorder, Ids);

    public ISourceKeyCatalog Catalog => new SourceKeyCatalog(Consumers.Cast<IPostingSource>());

    public MappingValidator MappingCheck => new(Catalog, Validator);

    public IEnumerable<object> Consumers =>
    [
        new PlayerAccountPostingConsumer(Auto, Inbox, Uow), new MarkerPostingConsumer(Auto, Inbox, Uow), new CashCompPaidPostingConsumer(Auto, Inbox, Uow),
        new CashCompGrantedPostingConsumer(Auto, Inbox, Uow), new VaultPostingConsumer(Auto, Inbox, Uow), new FbCashPostingConsumer(Auto, Inbox, Uow),
        new FbCompPostingConsumer(Auto, Inbox, Uow), new FbRoomChargePostingConsumer(Auto, Inbox, Uow),
        new PayrollPaidPostingConsumer(Auto, Inbox, Uow), new StaffAdvancePostingConsumer(Auto, Inbox, Uow), new TroncPostingConsumer(Auto, Inbox, Uow),
        new HotelFolioPostingConsumer(Auto, Inbox, Uow),
        new HotelCityLedgerPostingConsumer(Auto, Inbox, Uow),
    ];

    public async Task Approve(string key, string debit, string credit, decimal? taxRate = null, string? taxAccount = null)
    {
        var maker = UserId.New();
        var id = Guid.NewGuid();
        var propose = await new ProposeMappingHandler(Mappings, MappingCheck, Outbox, Uow, Clock)
            .Handle(new ProposeMappingCommand(T.Tenant, id, key, debit, credit, taxRate, taxAccount, T.Audit(maker)), default);
        Assert.True(propose.IsSuccess, propose.IsFailure ? propose.Error.Code : string.Empty);
        var decide = await new DecideMappingHandler(Mappings, MappingCheck, Outbox, Uow, Clock).Handle(new DecideMappingCommand(T.Tenant, id, true, T.Audit()), default);
        Assert.True(decide.IsSuccess);
    }

    public Task<Result<Guid>> PostManual(Guid id, decimal amount = 100m, string currency = "TRY", DateOnly? date = null, string debit = "100", string credit = "600") =>
        new PostJournalHandler(Validator, Poster, Uow, Clock).Handle(
            new PostJournalCommand(T.Tenant, id, date ?? T.Today, "Elle kayıt", [new ManualLine(debit, currency, "Debit", amount, null), new ManualLine(credit, currency, "Credit", amount, null)], T.Audit()),
            default);
}

public sealed class JournalHandlerTests
{
    [Fact]
    public async Task Manual_journal_is_posted_with_rate_and_audit_event_and_numbered()
    {
        var w = new World();
        var id = Guid.NewGuid();
        var result = await w.PostManual(id, 100m, "EUR");

        Assert.True(result.IsSuccess);
        var journal = w.Journals.Items[id];
        Assert.Equal(1, journal.Number);
        Assert.All(journal.Lines, l => Assert.Equal(38.5m, l.RateTry));
        var evt = Assert.IsType<AccountingChangedV1>(Assert.Single(w.Outbox.Events));
        Assert.Equal("JournalPosted", evt.Change);
        Assert.Equal(38.5m, evt.Lines[0].RateTry);
        Assert.Equal(1, w.Uow.Commits);
    }

    [Fact]
    public async Task Same_request_id_returns_same_result_and_different_content_is_rejected()
    {
        var w = new World();
        var id = Guid.NewGuid();
        await w.PostManual(id, 100m);

        var again = await w.PostManual(id, 100m);
        var different = await w.PostManual(id, 101m);

        Assert.Equal(id, again.Value);
        Assert.Single(w.Journals.Items);
        Assert.Equal(AccountingErrors.DuplicateRequestMismatch, different.Error);
    }

    [Fact]
    public async Task Unknown_inactive_account_missing_rate_and_closed_period_are_rejected_without_commit()
    {
        var w = new World();
        w.Accounts.Items["770"].Deactivate();
        w.Periods.Locks.Add(new PeriodLock(Guid.NewGuid(), T.Tenant, 2026, 11, T.Audit(), T.Now));

        Assert.Equal(AccountingErrors.AccountNotFound, (await w.PostManual(Guid.NewGuid(), credit: "999")).Error);
        Assert.Equal(AccountingErrors.AccountInactive, (await w.PostManual(Guid.NewGuid(), debit: "770")).Error);
        Assert.Equal(AccountingErrors.RateMissing, (await w.PostManual(Guid.NewGuid(), currency: "GBP")).Error);
        Assert.Equal(AccountingErrors.PeriodClosed, (await w.PostManual(Guid.NewGuid(), date: new DateOnly(2026, 11, 15))).Error);
        Assert.Empty(w.Journals.Items);
        Assert.Equal(0, w.Uow.Commits);
    }

    [Fact]
    public async Task Unbalanced_manual_journal_is_rejected()
    {
        var w = new World();
        var result = await new PostJournalHandler(w.Validator, w.Poster, w.Uow, w.Clock).Handle(
            new PostJournalCommand(T.Tenant, Guid.NewGuid(), T.Today, "Dengesiz", [new ManualLine("100", "TRY", "Debit", 10m, null), new ManualLine("600", "TRY", "Credit", 9m, null)], T.Audit()),
            default);
        Assert.Equal(AccountingErrors.Unbalanced, result.Error);
    }
}

public sealed class ReversalHandlerTests
{
    private static async Task<(World W, Guid JournalId)> Posted()
    {
        var w = new World();
        var id = Guid.NewGuid();
        await w.PostManual(id, 250m);
        return (w, id);
    }

    private static RequestReversalHandler Request(World w) => new(w.Poster, w.Reversals, w.Outbox, w.Uow, w.Clock);

    private static DecideReversalHandler Decide(World w) => new(w.Reversals, w.Poster, w.Ids, w.Outbox, w.Uow, w.Clock);

    [Fact]
    public async Task Reversal_needs_second_person_and_writes_negated_journal_once()
    {
        var (w, journalId) = await Posted();
        var maker = UserId.New();
        var requestId = Guid.NewGuid();
        Assert.True((await Request(w).Handle(new RequestReversalCommand(T.Tenant, requestId, journalId, T.Today, T.Audit(maker)), default)).IsSuccess);

        Assert.Equal(FourEyesDecision.SameUser, (await Decide(w).Handle(new DecideReversalCommand(T.Tenant, requestId, true, T.Audit(maker)), default)).Error);
        Assert.Single(w.Journals.Items);

        Assert.True((await Decide(w).Handle(new DecideReversalCommand(T.Tenant, requestId, true, T.Audit()), default)).IsSuccess);
        var reversal = w.Journals.Items.Values.Single(j => j.Source == JournalSource.Reversal);
        Assert.Equal(journalId, reversal.ReversesJournalId);
        Assert.Equal(0m, w.Journals.Items.Values.SelectMany(j => j.Lines).Sum(l => l.Amount));

        Assert.Equal(FourEyesDecision.AlreadyDecided, (await Decide(w).Handle(new DecideReversalCommand(T.Tenant, requestId, true, T.Audit()), default)).Error);
        Assert.Equal(AccountingErrors.AlreadyReversed,
            (await Request(w).Handle(new RequestReversalCommand(T.Tenant, Guid.NewGuid(), journalId, T.Today, T.Audit()), default)).Error);
    }

    [Fact]
    public async Task Rejected_reversal_allows_a_new_request_and_writes_nothing()
    {
        var (w, journalId) = await Posted();
        var requestId = Guid.NewGuid();
        await Request(w).Handle(new RequestReversalCommand(T.Tenant, requestId, journalId, T.Today, T.Audit()), default);
        await Decide(w).Handle(new DecideReversalCommand(T.Tenant, requestId, false, T.Audit()), default);

        Assert.Single(w.Journals.Items);
        Assert.True((await Request(w).Handle(new RequestReversalCommand(T.Tenant, Guid.NewGuid(), journalId, T.Today, T.Audit()), default)).IsSuccess);
    }

    [Fact]
    public async Task Period_lock_is_rechecked_at_approval()
    {
        var (w, journalId) = await Posted();
        var requestId = Guid.NewGuid();
        await Request(w).Handle(new RequestReversalCommand(T.Tenant, requestId, journalId, T.Today, T.Audit()), default);
        await new ClosePeriodHandler(w.Periods, w.Outbox, w.Uow, w.Clock).Handle(new ClosePeriodCommand(T.Tenant, Guid.NewGuid(), 2026, 12, T.Audit()), default);

        var decided = await Decide(w).Handle(new DecideReversalCommand(T.Tenant, requestId, true, T.Audit()), default);

        Assert.Equal(AccountingErrors.PeriodClosed, decided.Error);
        Assert.Single(w.Journals.Items);
        Assert.True(w.Reversals.Items[requestId].Decision.IsPending);
    }

    [Fact]
    public async Task Reversal_of_a_reversal_and_unknown_journal_are_rejected()
    {
        var (w, journalId) = await Posted();
        Assert.Equal(AccountingErrors.JournalNotFound,
            (await Request(w).Handle(new RequestReversalCommand(T.Tenant, Guid.NewGuid(), Guid.NewGuid(), T.Today, T.Audit()), default)).Error);

        var requestId = Guid.NewGuid();
        await Request(w).Handle(new RequestReversalCommand(T.Tenant, requestId, journalId, T.Today, T.Audit()), default);
        await Decide(w).Handle(new DecideReversalCommand(T.Tenant, requestId, true, T.Audit()), default);
        var reversalId = w.Journals.Items.Values.Single(j => j.Source == JournalSource.Reversal).Id;

        Assert.Equal(AccountingErrors.CannotReverseReversal,
            (await Request(w).Handle(new RequestReversalCommand(T.Tenant, Guid.NewGuid(), reversalId, T.Today, T.Audit()), default)).Error);
    }
}

public sealed class PeriodHandlerTests
{
    [Fact]
    public async Task Closing_is_idempotent_by_request_and_rejects_second_close_of_same_month()
    {
        var w = new World();
        var handler = new ClosePeriodHandler(w.Periods, w.Outbox, w.Uow, w.Clock);
        var id = Guid.NewGuid();

        Assert.True((await handler.Handle(new ClosePeriodCommand(T.Tenant, id, 2026, 11, T.Audit()), default)).IsSuccess);
        Assert.Equal(id, (await handler.Handle(new ClosePeriodCommand(T.Tenant, id, 2026, 11, T.Audit()), default)).Value);
        Assert.Equal(AccountingErrors.PeriodAlreadyClosed, (await handler.Handle(new ClosePeriodCommand(T.Tenant, Guid.NewGuid(), 2026, 11, T.Audit()), default)).Error);
        Assert.Equal(AccountingErrors.DuplicateRequestMismatch, (await handler.Handle(new ClosePeriodCommand(T.Tenant, id, 2026, 10, T.Audit()), default)).Error);
        Assert.Equal(AccountingErrors.InvalidPeriod, (await handler.Handle(new ClosePeriodCommand(T.Tenant, Guid.NewGuid(), 2026, 13, T.Audit()), default)).Error);
    }
}

public sealed class MappingHandlerTests
{
    [Fact]
    public async Task Proposal_needs_known_key_active_accounts_and_second_approver()
    {
        var w = new World();
        var propose = new ProposeMappingHandler(w.Mappings, w.MappingCheck, w.Outbox, w.Uow, w.Clock);
        var maker = UserId.New();

        Assert.Equal(AccountingErrors.UnknownSourceKey, (await propose.Handle(new ProposeMappingCommand(T.Tenant, Guid.NewGuid(), "nope.Key", "100", "600", null, null, T.Audit(maker)), default)).Error);
        Assert.Equal(AccountingErrors.AccountNotFound, (await propose.Handle(new ProposeMappingCommand(T.Tenant, Guid.NewGuid(), "marker.Approved", "100", "999", null, null, T.Audit(maker)), default)).Error);

        var id = Guid.NewGuid();
        Assert.True((await propose.Handle(new ProposeMappingCommand(T.Tenant, id, "marker.Approved", "120", "100", null, null, T.Audit(maker)), default)).IsSuccess);
        Assert.Equal(AccountingErrors.PendingMappingExists,
            (await propose.Handle(new ProposeMappingCommand(T.Tenant, Guid.NewGuid(), "marker.Approved", "120", "600", null, null, T.Audit(maker)), default)).Error);

        var decide = new DecideMappingHandler(w.Mappings, w.MappingCheck, w.Outbox, w.Uow, w.Clock);
        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideMappingCommand(T.Tenant, id, true, T.Audit(maker)), default)).Error);
        Assert.Null(await w.Mappings.Active(T.Tenant, "marker.Approved", default));
        Assert.True((await decide.Handle(new DecideMappingCommand(T.Tenant, id, true, T.Audit()), default)).IsSuccess);
        Assert.Equal("120", (await w.Mappings.Active(T.Tenant, "marker.Approved", default))!.DebitAccount);
        Assert.Contains(w.Outbox.Events.OfType<AccountingChangedV1>(), e => e.Change == "MappingApproved");
    }

    [Fact]
    public async Task Account_deactivated_before_approval_blocks_the_decision()
    {
        var w = new World();
        var id = Guid.NewGuid();
        await new ProposeMappingHandler(w.Mappings, w.MappingCheck, w.Outbox, w.Uow, w.Clock)
            .Handle(new ProposeMappingCommand(T.Tenant, id, "marker.Approved", "120", "100", null, null, T.Audit()), default);
        w.Accounts.Items["120"].Deactivate();

        var decided = await new DecideMappingHandler(w.Mappings, w.MappingCheck, w.Outbox, w.Uow, w.Clock).Handle(new DecideMappingCommand(T.Tenant, id, true, T.Audit()), default);

        Assert.Equal(AccountingErrors.AccountInactive, decided.Error);
    }
}

public sealed class AutoPostingTests
{
    private static MarkerChangedV1 Marker(Guid? eventId = null, string change = "Approved", decimal amount = 500m, string currency = "TRY", DateTimeOffset? at = null) => new(
        eventId ?? Guid.NewGuid(), Guid.NewGuid(), at ?? T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), Guid.NewGuid(), change, currency, amount, T.Today, null, 0m, Guid.NewGuid());

    private static MarkerPostingConsumer Consumer(World w) => new(w.Auto, w.Inbox, w.Uow);

    [Fact]
    public async Task Unmapped_event_goes_to_suspense_and_is_not_lost()
    {
        var w = new World();
        await Consumer(w).Handle(Marker(), default);

        var item = Assert.Single(w.Suspense.Items.Values);
        Assert.Equal(SuspenseReason.Unmapped, item.Reason);
        Assert.Equal(500m, item.Amount);
        Assert.Empty(w.Journals.Items);
        Assert.Equal(1, w.Uow.Commits);
    }

    [Fact]
    public async Task Mapped_event_posts_one_auto_journal_and_replay_is_a_noop()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        var e = Marker();

        await Consumer(w).Handle(e, default);
        await Consumer(w).Handle(e, default);                // inbox
        await new MarkerPostingConsumer(w.Auto, new FakeInbox(), w.Uow).Handle(e, default);   // inbox'sız tekrar: deterministik kimlik

        var journal = Assert.Single(w.Journals.Items.Values);
        Assert.Equal(JournalSource.Auto, journal.Source);
        Assert.Equal("marker.Approved", journal.SourceKey);
        Assert.Equal(e.Audit.Actor, journal.Audit.Actor);
        Assert.Equal([("120", 500m), ("100", -500m)], journal.Lines.Select(l => (l.AccountCode, l.Amount)));
        Assert.Empty(w.Suspense.Items);
    }

    [Fact]
    public async Task Requested_and_rejected_changes_post_nothing()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        await Consumer(w).Handle(Marker(change: "Requested"), default);
        await Consumer(w).Handle(Marker(change: "Rejected"), default);
        Assert.Empty(w.Journals.Items);
        Assert.Empty(w.Suspense.Items);
    }

    [Fact]
    public async Task Missing_rate_and_closed_period_go_to_suspense_then_reprocess_resolves()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        w.Rates.Rates.Clear();
        w.Periods.Locks.Add(new PeriodLock(Guid.NewGuid(), T.Tenant, 2026, 11, T.Audit(), T.Now));

        await Consumer(w).Handle(Marker(currency: "EUR"), default);
        await Consumer(w).Handle(Marker(at: new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero)), default);

        Assert.Equal([SuspenseReason.RateMissing, SuspenseReason.PeriodClosed], w.Suspense.Items.Values.Select(i => i.Reason).Order());

        var reprocess = new ReprocessSuspenseHandler(w.Suspense, w.Auto, w.Poster, w.Outbox, w.Uow, w.Clock);
        var first = await reprocess.Handle(new ReprocessSuspenseCommand(T.Tenant, null, T.Audit()), default);
        Assert.Equal(new ReprocessSummary(2, 0, 2), first.Value);

        w.Rates.Rates["EUR"] = new("EUR", 38m, 39m, T.Now);
        var second = await reprocess.Handle(new ReprocessSuspenseCommand(T.Tenant, T.Today, T.Audit()), default);
        Assert.Equal(new ReprocessSummary(2, 2, 0), second.Value);
        Assert.Equal(2, w.Journals.Items.Count);
        Assert.All(w.Suspense.Items.Values, i => Assert.Equal(SuspenseStatus.Resolved, i.Status));
        Assert.Equal(new ReprocessSummary(0, 0, 0), (await reprocess.Handle(new ReprocessSuspenseCommand(T.Tenant, null, T.Audit()), default)).Value);
    }

    [Fact]
    public async Task Inactive_mapping_account_goes_to_suspense()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        w.Accounts.Items["100"].Deactivate();
        await Consumer(w).Handle(Marker(), default);
        Assert.Equal(SuspenseReason.AccountInvalid, Assert.Single(w.Suspense.Items.Values).Reason);
    }

    [Fact]
    public async Task Fb_cash_with_configured_tax_posts_three_balanced_lines()
    {
        var w = new World();
        await w.Approve("fb.cash_received", "100", "600", 10m, "391");
        var e = new FbCashReceivedV1(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), Guid.NewGuid(), "TRY", 110m);

        await new FbCashPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(e, default);

        var journal = Assert.Single(w.Journals.Items.Values);
        Assert.Equal([("100", 110m), ("600", -100m), ("391", -10m)], journal.Lines.Select(l => (l.AccountCode, l.Amount)));
    }

    [Fact]
    public async Task Vault_external_movements_sum_per_currency_and_internal_ones_are_skipped()
    {
        var w = new World();
        await w.Approve("vault.ExternalIn", "100", "600");
        VaultOperationChangedV1 Op(string kind) => new(
            Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), kind, "Approved", null, false,
            [new VaultLineDto("Cash", "TRY", 100m), new VaultLineDto("Cash", "TRY", 50m), new VaultLineDto("Cash", "EUR", 10m)]);
        var consumer = new VaultPostingConsumer(w.Auto, w.Inbox, w.Uow);

        await consumer.Handle(Op("DrawerIssue"), default);
        Assert.Empty(w.Journals.Items);
        Assert.Empty(w.Suspense.Items);

        await consumer.Handle(Op("ExternalIn"), default);
        Assert.Equal(2, w.Journals.Items.Count + w.Suspense.Items.Count);
        Assert.Contains(w.Journals.Items.Values, j => j.Lines[0].Amount == 150m && j.Lines[0].Currency == "TRY");
    }

    [Fact]
    public async Task Player_account_skips_internal_kinds_and_swaps_sides_for_negative_hand_result()
    {
        var w = new World();
        await w.Approve("player_account.HandResult", "120", "600");
        PlayerAccountChangedV1 Tx(string kind, string change, decimal amount) => new(
            Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), Guid.NewGuid(), kind, change, "Chips", "TRY", amount, null, null, false, null, null, []);
        var consumer = new PlayerAccountPostingConsumer(w.Auto, w.Inbox, w.Uow);

        await consumer.Handle(Tx("PlaqueExchange", "Approved", 100m), default);
        await consumer.Handle(Tx("MarkerIssue", "Approved", 100m), default);
        await consumer.Handle(Tx("HandResult", "Requested", 100m), default);
        Assert.Empty(w.Journals.Items);
        Assert.Empty(w.Suspense.Items);

        await consumer.Handle(Tx("HandResult", "Approved", -75m), default);
        Assert.Equal([("120", -75m), ("600", 75m)], Assert.Single(w.Journals.Items.Values).Lines.Select(l => (l.AccountCode, l.Amount)));
    }

    [Fact]
    public void Catalog_lists_every_key_once()
    {
        var keys = new World().Catalog.All.Select(k => k.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Contains("marker.Repaid", keys);
        Assert.Contains("fb.room_charge", keys);
        Assert.Contains("cash_comp.Granted", keys);
    }
}
