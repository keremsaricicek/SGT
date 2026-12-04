using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application;
using Sgt.Modules.Accounting.Application.Journals;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Application.Reports;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Accounting.Tests;

/// <summary>Finans/veri denetimi düzeltmeleri (04.12.2026): TRY denge, kimlik kaçırma, askı akışı, çift teslimat.</summary>
public sealed class TryBalanceTests
{
    private static readonly AuditContext Audit = T.Audit();

    // 1,00 EUR = 0,33 + 0,33 + 0,34 bölünür; kur 1,005 ile satır başına yuvarlama TRY toplamını 0,01 saptırır.
    private static Result<Journal> Split() => Journal.Post(
        Guid.NewGuid(), T.Tenant, T.Today, "Bölünmüş tahsilat", JournalSource.Manual, null, null, 0,
        [
            new JournalLineDraft("100", "EUR", 1.00m, null),
            new JournalLineDraft("600", "EUR", -0.33m, null),
            new JournalLineDraft("600", "EUR", -0.33m, null),
            new JournalLineDraft("391", "EUR", -0.34m, null),
        ],
        new Dictionary<string, decimal> { ["TRY"] = 1m, ["EUR"] = 1.005m }, Audit, T.Now);

    [Fact]
    public void Foreign_currency_rounding_never_leaves_the_try_side_unbalanced()
    {
        var journal = Split().Value;

        Assert.Equal(0m, journal.Lines.Sum(l => l.Amount));
        Assert.Equal(0m, journal.Lines.Sum(l => l.TryAmount));
        Assert.All(journal.Lines, l => Assert.InRange(Math.Abs(l.TryAmount - Journal.TryOf(l.Amount, l.RateTry)), 0m, 0.02m));
    }

    [Fact]
    public void Try_balance_holds_for_many_rates_and_splits_and_for_reversals()
    {
        var random = new Random(34);
        for (var n = 0; n < 200; n++)
        {
            var rate = Math.Round(0.5m + (decimal)random.NextDouble() * 60m, 6);
            var parts = Enumerable.Range(0, random.Next(2, 9)).Select(_ => Math.Round(0.01m + (decimal)random.NextDouble() * 500m, 2)).ToList();
            var lines = parts.Select(p => new JournalLineDraft("600", "EUR", -p, null)).Append(new JournalLineDraft("100", "EUR", parts.Sum(), null)).ToList();
            var journal = Journal.Post(Guid.NewGuid(), T.Tenant, T.Today, "x", JournalSource.Manual, null, null, 0, lines, new Dictionary<string, decimal> { ["EUR"] = rate }, Audit, T.Now).Value;
            var reversal = Journal.ReverseOf(journal, Guid.NewGuid(), T.Today, Audit, T.Now).Value;

            Assert.Equal(0m, journal.Lines.Sum(l => l.TryAmount));
            Assert.Equal(0m, journal.Lines.Concat(reversal.Lines).Sum(l => l.TryAmount));
            Assert.All(journal.Lines, l => Assert.True((l.Amount > 0 && l.TryAmount >= 0) || (l.Amount < 0 && l.TryAmount <= 0)));
        }
    }

    [Fact]
    public async Task Trial_balance_and_balance_sheet_prove_try_balance_and_flag_a_broken_ledger()
    {
        var journal = Split().Value;
        BalanceRow Row(string code, AccountKind kind, JournalLine line) => new(
            code, code, kind, "EUR", 0m, 0m, line.Amount > 0 ? line.Amount : 0m, line.Amount < 0 ? -line.Amount : 0m, line.TryAmount > 0 ? line.TryAmount : 0m, line.TryAmount < 0 ? -line.TryAmount : 0m);
        var rows = journal.Lines.Select((l, i) => Row($"{100 + i}", i == 0 ? AccountKind.Asset : AccountKind.Income, l)).ToArray();

        var trial = (await new TrialBalanceHandler(new FakeReader(rows)).Handle(new TrialBalanceQuery(T.Tenant, T.Today, T.Today), default)).Value;
        Assert.True(trial.TryTotal.IsBalanced);
        Assert.Equal(trial.TryTotal.Debit, trial.TryTotal.Credit);

        var broken = rows.Select(r => r with { DebitTry = r.DebitTry + 0.01m }).ToArray();
        Assert.False((await new TrialBalanceHandler(new FakeReader(broken)).Handle(new TrialBalanceQuery(T.Tenant, T.Today, T.Today), default)).Value.TryTotal.IsBalanced);

        var cumulative = journal.Lines.Select((l, i) => new BalanceRow($"{100 + i}", "h", i == 0 ? AccountKind.Asset : AccountKind.Income, "EUR", l.Amount, l.TryAmount, 0m, 0m, 0m, 0m)).ToArray();
        Assert.True((await new BalanceSheetHandler(new FakeReader(cumulative)).Handle(new BalanceSheetQuery(T.Tenant, T.Today), default)).Value.IsBalancedTry);
    }
}

public sealed class IdentityHijackTests
{
    private static MarkerChangedV1 Marker(Guid? eventId = null, string currency = "TRY") => new(
        eventId ?? Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), Guid.NewGuid(), "Approved", currency, 500m, T.Today, null, 0m, Guid.NewGuid());

    [Fact]
    public void Derived_ids_are_keyed_reserved_and_stable()
    {
        var a = new DeterministicIds(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
        var b = new DeterministicIds(Enumerable.Range(2, 32).Select(i => (byte)i).ToArray());
        var evt = Guid.NewGuid();

        Assert.Equal(a.For(T.Tenant, evt, 0, "journal"), a.For(T.Tenant, evt, 0, "journal"));
        Assert.NotEqual(a.For(T.Tenant, evt, 0, "journal"), b.For(T.Tenant, evt, 0, "journal"));
        Assert.NotEqual(a.For(T.Tenant, evt, 0, "journal"), a.For(T.Tenant, evt, 0, "reversal"));
        Assert.NotEqual(a.For(T.Tenant, evt, 0, "journal"), a.For(T.Tenant, evt, 1, "journal"));
        Assert.NotEqual(a.For(T.Tenant, evt, 0, "journal"), a.For(new TenantId(Guid.NewGuid()), evt, 0, "journal"));
        Assert.True(DeterministicIds.IsReserved(a.For(T.Tenant, evt, 0, "journal")));
        Assert.False(DeterministicIds.IsReserved(Guid.NewGuid()));
        Assert.False(DeterministicIds.IsReserved(Guid.CreateVersion7()));
        Assert.Throws<ArgumentException>(() => new DeterministicIds(new byte[8]));
    }

    [Fact]
    public async Task Manual_journal_cannot_use_a_system_reserved_id()
    {
        var w = new World();
        var taken = w.Ids.For(T.Tenant, Guid.NewGuid(), 0, "journal");

        Assert.Equal(AccountingErrors.ReservedId, (await w.PostManual(taken)).Error);
        Assert.Empty(w.Journals.Items);
    }

    [Fact]
    public async Task Auto_posting_is_not_skipped_by_a_foreign_journal_with_the_same_id_and_goes_to_suspense_as_conflict()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        var e = Marker();
        var id = w.Ids.For(T.Tenant, e.EventId, 0, "journal");
        // Ele geçirilmiş senaryo: aynı kimlikte elle yevmiye (kimlik kısıtı atlatılmış gibi doğrudan depoda).
        w.Journals.Add(Journal.Post(id, T.Tenant, T.Today, "Elle", JournalSource.Manual, null, null, 0,
            [new JournalLineDraft("100", "TRY", 1m, null), new JournalLineDraft("600", "TRY", -1m, null)], new Dictionary<string, decimal> { ["TRY"] = 1m }, T.Audit(), T.Now).Value);

        await new MarkerPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(e, default);

        Assert.Equal(SuspenseReason.IdConflict, Assert.Single(w.Suspense.Items.Values).Reason);
        Assert.Single(w.Journals.Items);
        Assert.Equal(JournalSource.Manual, w.Journals.Items[id].Source);
    }

    [Fact]
    public async Task Replay_decision_rests_on_the_source_tuple_not_on_a_guessable_id()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        var e = Marker();

        await new MarkerPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(e, default);
        await new MarkerPostingConsumer(w.Auto, new FakeInbox(), w.Uow).Handle(e, default);

        var journal = Assert.Single(w.Journals.Items.Values);
        Assert.Equal((JournalSource.Auto, e.EventId, 0), (journal.Source, journal.SourceEventId, journal.SourceSeq));
        Assert.True(DeterministicIds.IsReserved(journal.Id));
    }

    [Fact]
    public async Task Reversal_id_cannot_be_pre_claimed_by_a_manual_journal()
    {
        var w = new World();
        var original = Guid.NewGuid();
        await w.PostManual(original, 250m);
        var requestId = Guid.NewGuid();
        await new RequestReversalHandler(w.Poster, w.Reversals, w.Outbox, w.Uow, w.Clock).Handle(new RequestReversalCommand(T.Tenant, requestId, original, T.Today, T.Audit()), default);
        var reversalId = w.Ids.For(T.Tenant, requestId, 0, "reversal");

        // Önceden alma denemesi: ayrılmış kimlik elle yazılamaz.
        Assert.Equal(AccountingErrors.ReservedId, (await w.PostManual(reversalId)).Error);

        // Depoda yine de başka türde kayıt bulunursa onay kilitlenmez, açık hata verir.
        w.Journals.Add(Journal.Post(reversalId, T.Tenant, T.Today, "Elle", JournalSource.Manual, null, null, 0,
            [new JournalLineDraft("100", "TRY", 1m, null), new JournalLineDraft("600", "TRY", -1m, null)], new Dictionary<string, decimal> { ["TRY"] = 1m }, T.Audit(), T.Now).Value);
        var decided = await new DecideReversalHandler(w.Reversals, w.Poster, w.Ids, w.Outbox, w.Uow, w.Clock).Handle(new DecideReversalCommand(T.Tenant, requestId, true, T.Audit()), default);
        Assert.Equal(AccountingErrors.IdConflict, decided.Error);
        Assert.True(w.Reversals.Items[requestId].Decision.IsPending);
    }

    [Fact]
    public async Task Unsupported_currency_goes_to_suspense_instead_of_failing_and_stays_open_on_reprocess()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");

        await new MarkerPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(Marker(currency: "JPY"), default);
        await new MarkerPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(Marker(currency: "bozuk-kod"), default);

        Assert.Equal(2, w.Suspense.Items.Count);
        Assert.All(w.Suspense.Items.Values, i => Assert.Equal(SuspenseReason.UnsupportedCurrency, i.Reason));
        Assert.Equal(["JPY", "XXX"], w.Suspense.Items.Values.Select(i => i.Currency).Order(StringComparer.Ordinal));
        Assert.Empty(w.Journals.Items);

        var reprocess = new ReprocessSuspenseHandler(w.Suspense, w.Auto, w.Poster, w.Outbox, w.Uow, w.Clock);
        Assert.Equal(new ReprocessSummary(2, 0, 2), (await reprocess.Handle(new ReprocessSuspenseCommand(T.Tenant, null, T.Audit()), default)).Value);
    }

    [Fact]
    public async Task Same_fb_payment_delivered_with_different_event_ids_posts_once()
    {
        var w = new World();
        await w.Approve("fb.cash_received", "100", "600");
        var payment = Guid.NewGuid();
        FbCashReceivedV1 Event() => new(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), payment, "TRY", 110m);

        var consumer = new FbCashPostingConsumer(w.Auto, w.Inbox, w.Uow);
        await consumer.Handle(Event(), default);
        await consumer.Handle(Event(), default);

        Assert.Single(w.Journals.Items);
        Assert.Empty(w.Suspense.Items);
    }

    [Fact]
    public async Task Late_event_is_posted_with_the_mapping_in_force_at_posting_time()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        var late = Marker();

        await w.Approve("marker.Approved", "770", "100"); // eşleme sonradan değişti
        await new MarkerPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(late with { OccurredAt = T.Now.AddDays(-2) }, default);

        // Karar: yürürlükteki eşleme kayıt anında uygulanır; kayıt satırlarında hesap kodunu saklar (geçmiş bozulmaz).
        Assert.Equal("770", Assert.Single(w.Journals.Items.Values).Lines[0].AccountCode);
    }
}

public sealed class SuspenseFlowTests
{
    private static SuspenseItem Item(string key, int second) => SuspenseItem.Record(
        Guid.NewGuid(), T.Tenant, Guid.NewGuid(), 0, key, "TRY", 100m, "askı", T.Now, SuspenseReason.Unmapped, T.Audit(), T.Now.AddSeconds(second));

    [Fact]
    public async Task Unresolvable_items_do_not_block_the_queue_the_cursor_moves_on()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        for (var i = 0; i < ReprocessSuspenseHandler.BatchSize; i++)
        {
            var stuck = Item("vault.ExternalOut", i); // eşlemesi yok: hiç çözülmez
            w.Suspense.Items[stuck.Id] = stuck;
        }

        var resolvable = Item("marker.Approved", 1000);
        w.Suspense.Items[resolvable.Id] = resolvable;
        var handler = new ReprocessSuspenseHandler(w.Suspense, w.Auto, w.Poster, w.Outbox, w.Uow, w.Clock);

        var first = (await handler.Handle(new ReprocessSuspenseCommand(T.Tenant, null, T.Audit()), default)).Value;
        Assert.Equal((ReprocessSuspenseHandler.BatchSize, 0), (first.Attempted, first.Resolved));
        Assert.NotNull(first.NextCursor);

        var second = (await handler.Handle(new ReprocessSuspenseCommand(T.Tenant, null, T.Audit(), first.NextCursor), default)).Value;
        Assert.Equal((1, 1, (string?)null), (second.Attempted, second.Resolved, second.NextCursor));
        Assert.Equal(SuspenseStatus.Resolved, w.Suspense.Items[resolvable.Id].Status);
        Assert.Equal(AccountingErrors.InvalidPage, (await handler.Handle(new ReprocessSuspenseCommand(T.Tenant, null, T.Audit(), "bozuk"), default)).Error);
    }

    [Fact]
    public async Task A_failed_resolve_never_leaks_the_journal_into_the_commit()
    {
        var w = new World();
        await w.Approve("marker.Approved", "120", "100");
        var done = Item("marker.Approved", 1);
        done.Resolve(Guid.NewGuid(), T.Audit(), T.Now); // zaten çözülmüş ama liste onu tutarsız biçimde döndürür
        w.Suspense.Items[done.Id] = done;
        w.Suspense.IgnoreStatusFilter = true;
        var commitsBefore = w.Uow.Commits;
        var eventsBefore = w.Outbox.Events.Count;

        var summary = (await new ReprocessSuspenseHandler(w.Suspense, w.Auto, w.Poster, w.Outbox, w.Uow, w.Clock).Handle(new ReprocessSuspenseCommand(T.Tenant, null, T.Audit()), default)).Value;

        Assert.Equal(0, summary.Resolved);
        Assert.Empty(w.Journals.Items);
        Assert.Equal(commitsBefore, w.Uow.Commits);
        Assert.Equal(eventsBefore, w.Outbox.Events.Count);
    }
}
