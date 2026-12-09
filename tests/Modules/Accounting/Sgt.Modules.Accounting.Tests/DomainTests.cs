using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Tests;

public sealed class AccountTests
{
    [Theory]
    [InlineData("100")]
    [InlineData("100.01")]
    [InlineData("320.05.002")]
    public void Valid_codes_are_accepted(string code)
    {
        var parent = Account.ParentOf(code) is { } p ? Account.Restore(T.Tenant, p, "Üst", AccountKind.Asset, true, T.Audit(), T.Now) : null;
        Assert.True(Account.Define(T.Tenant, code, "Kasa", AccountKind.Asset, parent, T.Audit(), T.Now).IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("100.")]
    [InlineData(".01")]
    [InlineData("100..01")]
    [InlineData("1 00")]
    public void Invalid_codes_are_rejected(string code) =>
        Assert.Equal(AccountingErrors.InvalidAccountCode, Account.Define(T.Tenant, code, "Kasa", AccountKind.Asset, null, T.Audit(), T.Now).Error);

    [Fact]
    public void Sub_account_needs_parent_of_same_kind()
    {
        var parent = Account.Restore(T.Tenant, "100", "Kasa", AccountKind.Asset, true, T.Audit(), T.Now);
        Assert.Equal(AccountingErrors.ParentAccountMissing, Account.Define(T.Tenant, "100.01", "TL", AccountKind.Asset, null, T.Audit(), T.Now).Error);
        Assert.Equal(AccountingErrors.ParentKindMismatch, Account.Define(T.Tenant, "100.01", "TL", AccountKind.Liability, parent, T.Audit(), T.Now).Error);
        Assert.True(Account.Define(T.Tenant, "100.01", "TL", AccountKind.Asset, parent, T.Audit(), T.Now).IsSuccess);
    }
}

public sealed class JournalTests
{
    private static JournalLineDraft D(string account, string currency, decimal amount) => new(account, currency, amount, null);

    private static Result<Journal> Post(params JournalLineDraft[] lines) => PostRated(new FixedRates(), lines);

    private static Result<Journal> PostRated(IReadOnlyDictionary<string, decimal> rates, params JournalLineDraft[] lines) =>
        Journal.Post(Guid.NewGuid(), T.Tenant, T.Today, "Test", JournalSource.Manual, null, null, 0, lines, rates, T.Audit(), T.Now);

    private sealed class FixedRates : Dictionary<string, decimal>
    {
        public FixedRates()
        {
            this["TRY"] = 1m;
            this["EUR"] = 38.123456m;
            this["USD"] = 35m;
        }
    }

    [Fact]
    public void Balanced_journal_is_posted_with_rate_and_try_equivalent()
    {
        var result = Post(D("100", "EUR", 100m), D("600", "EUR", -100m));

        var journal = result.Value;
        Assert.Equal(2, journal.Lines.Count);
        Assert.All(journal.Lines, l => Assert.Equal(38.123456m, l.RateTry));
        Assert.Equal(3812.35m, journal.Lines[0].TryAmount);
        Assert.Equal(-3812.35m, journal.Lines[1].TryAmount);
    }

    [Fact]
    public void Each_currency_must_balance_separately()
    {
        // TRY ve EUR toplamları ayrı ayrı sıfır olmalı; birinin fazlası diğerini kapatmaz.
        Assert.Equal(AccountingErrors.Unbalanced, Post(D("100", "TRY", 100m), D("600", "EUR", -100m)).Error);
        Assert.True(Post(D("100", "TRY", 100m), D("600", "TRY", -100m), D("100", "EUR", 5m), D("600", "EUR", -5m)).IsSuccess);
    }

    [Fact]
    public void At_least_two_lines_are_required()
    {
        Assert.Equal(AccountingErrors.TooFewLines, Post(D("100", "TRY", 0.01m)).Error);
        Assert.Equal(AccountingErrors.TooFewLines, Post().Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10.123)]
    public void Zero_and_over_scaled_amounts_are_rejected(decimal amount) =>
        Assert.Equal(AccountingErrors.InvalidAmount, Post(D("100", "TRY", amount), D("600", "TRY", -amount)).Error);

    [Fact]
    public void Unsupported_currency_and_missing_rate_are_rejected()
    {
        Assert.Equal(AccountingErrors.UnsupportedCurrency, Post(D("100", "JPY", 1m), D("600", "JPY", -1m)).Error);
        Assert.Equal(AccountingErrors.RateMissing, Post(D("100", "GBP", 1m), D("600", "GBP", -1m)).Error);
    }

    [Fact]
    public void Description_is_required()
    {
        var result = Journal.Post(Guid.NewGuid(), T.Tenant, T.Today, " ", JournalSource.Manual, null, null, 0,
            [D("100", "TRY", 1m), D("600", "TRY", -1m)], new FixedRates(), T.Audit(), T.Now);
        Assert.Equal(AccountingErrors.InvalidDescription, result.Error);
    }

    [Fact]
    public void Reversal_negates_every_line_and_links_original()
    {
        var original = Post(D("100", "EUR", 100m), D("600", "EUR", -100m)).Value;
        var reversal = Journal.ReverseOf(original, Guid.NewGuid(), T.Today, T.Audit(), T.Now);

        Assert.Equal(JournalSource.Reversal, reversal.Value.Source);
        Assert.Equal(original.Id, reversal.Value.ReversesJournalId);
        Assert.Equal(original.Lines.Select(l => -l.Amount), reversal.Value.Lines.Select(l => l.Amount));
        Assert.Equal(original.Lines.Select(l => -l.TryAmount), reversal.Value.Lines.Select(l => l.TryAmount));
    }

    [Fact]
    public void Reversal_cannot_be_reversed_again()
    {
        var original = Post(D("100", "TRY", 100m), D("600", "TRY", -100m)).Value;
        var reversal = Journal.ReverseOf(original, Guid.NewGuid(), T.Today, T.Audit(), T.Now).Value;
        Assert.Equal(AccountingErrors.CannotReverseReversal, Journal.ReverseOf(reversal, Guid.NewGuid(), T.Today, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Same_request_detection_ignores_line_order()
    {
        var drafts = new[] { D("100", "TRY", 100m), D("600", "TRY", -100m) };
        var journal = PostRated(new FixedRates(), drafts).Value;
        Assert.True(journal.IsSameRequest(T.Today, "Test", [drafts[1], drafts[0]]));
        Assert.False(journal.IsSameRequest(T.Today, "Test", [D("100", "TRY", 101m), D("600", "TRY", -101m)]));
        Assert.False(journal.IsSameRequest(T.Today.AddDays(1), "Test", drafts));
    }
}

public sealed class MappingTests
{
    [Fact]
    public void Plain_mapping_debits_and_credits_gross_amount()
    {
        var mapping = new PostingMapping("marker.Approved", "120", "100", null, null);
        var lines = mapping.Split("TRY", 100m).Value;
        Assert.Equal([("120", 100m), ("100", -100m)], lines.Select(l => (l.AccountCode, l.Amount)));
    }

    [Fact]
    public void Negative_amount_swaps_sides()
    {
        var mapping = new PostingMapping("player_account.HandResult", "120", "600", null, null);
        var lines = mapping.Split("TRY", -50m).Value;
        Assert.Equal([("120", -50m), ("600", 50m)], lines.Select(l => (l.AccountCode, l.Amount)));
    }

    [Fact]
    public void Configured_tax_rate_splits_credit_side_into_net_and_tax()
    {
        var mapping = new PostingMapping("fb.cash_received", "100", "600", 10m, "391");
        var lines = mapping.Split("TRY", 110m).Value;
        Assert.Equal([("100", 110m), ("600", -100m), ("391", -10m)], lines.Select(l => (l.AccountCode, l.Amount)));
        Assert.Equal(0m, lines.Sum(l => l.Amount));
    }

    [Fact]
    public void Tax_rounding_keeps_the_entry_balanced()
    {
        var mapping = new PostingMapping("fb.cash_received", "100", "600", 20m, "391");
        var lines = mapping.Split("EUR", 10.01m).Value;
        Assert.Equal(0m, lines.Sum(l => l.Amount));
        Assert.Equal(-8.34m, lines[1].Amount);
        Assert.Equal(-1.67m, lines[2].Amount);
    }

    [Fact]
    public void Zero_rate_means_no_tax_line()
    {
        var mapping = new PostingMapping("fb.cash_received", "100", "600", 0m, "391");
        Assert.Equal(2, mapping.Split("TRY", 100m).Value.Count);
    }

    [Theory]
    [InlineData(-1, "391")]
    [InlineData(101, "391")]
    [InlineData(10, null)]
    public void Invalid_tax_configuration_is_rejected(int rate, string? taxAccount)
    {
        var proposal = MappingProposal.Propose(Guid.NewGuid(), T.Tenant, "fb.cash_received", "100", "600", rate, taxAccount, T.Audit(), T.Now);
        Assert.Equal(AccountingErrors.InvalidTaxRate, proposal.Error);
    }

    [Fact]
    public void Mapping_proposal_needs_a_second_person()
    {
        var maker = UserId.New();
        var proposal = MappingProposal.Propose(Guid.NewGuid(), T.Tenant, "marker.Approved", "120", "100", null, null, T.Audit(maker), T.Now).Value;

        Assert.Equal(FourEyesDecision.SameUser, proposal.Decide(true, T.Audit(maker), T.Now).Error);
        Assert.True(proposal.Decide(true, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, proposal.Decide(false, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Debit_and_credit_accounts_must_differ()
    {
        Assert.Equal(AccountingErrors.MappingAccountsSame,
            MappingProposal.Propose(Guid.NewGuid(), T.Tenant, "marker.Approved", "100", "100", null, null, T.Audit(), T.Now).Error);
    }
}

public sealed class ReversalRequestTests
{
    [Fact]
    public void Reversal_request_is_four_eyes()
    {
        var maker = UserId.New();
        var request = ReversalRequest.Open(Guid.NewGuid(), T.Tenant, Guid.NewGuid(), T.Today, T.Audit(maker), T.Now);
        Assert.Equal(FourEyesDecision.SameUser, request.Decide(true, T.Audit(maker), T.Now).Error);
        Assert.True(request.Decide(true, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(DecisionStatus.Approved, request.Decision.Status);
    }
}

public sealed class SuspenseTests
{
    [Fact]
    public void Suspense_item_resolves_once()
    {
        var item = SuspenseItem.Record(Guid.NewGuid(), T.Tenant, Guid.NewGuid(), 0, "marker.Approved", "TRY", 10m, "Marker", T.Now, SuspenseReason.Unmapped, T.Audit(), T.Now);
        Assert.True(item.IsOpen);
        Assert.True(item.Resolve(Guid.NewGuid(), T.Audit(), T.Now).IsSuccess);
        Assert.False(item.IsOpen);
        Assert.True(item.Resolve(Guid.NewGuid(), T.Audit(), T.Now).IsFailure);
    }
}

public sealed class StandardChartTests
{
    [Fact]
    public void Standard_chart_has_unique_valid_codes_and_known_parents()
    {
        var all = StandardChart.Accounts;
        Assert.Equal(all.Count, all.Select(a => a.Code).Distinct().Count());
        Assert.All(all, a => Assert.True(Account.IsValidCode(a.Code)));
        Assert.Contains(all, a => a.Code == "100" && a.Kind == AccountKind.Asset);
    }
}

public sealed class JournalPropertyTests
{
    private static readonly string[] Currencies = ["TRY", "EUR", "USD"];
    private static readonly Dictionary<string, decimal> Rates = new() { ["TRY"] = 1m, ["EUR"] = 38.5m, ["USD"] = 35.25m };

    /// <summary>Rastgele dengeli kayıtlar her zaman yazılır ve para birimi başına toplam sıfırdır; bir satırı bozmak her zaman reddedilir.</summary>
    [Fact]
    public void Random_balanced_journals_always_sum_to_zero_per_currency_and_any_tampering_is_rejected()
    {
        var random = new Random(20261204);
        for (var run = 0; run < 300; run++)
        {
            var drafts = new List<JournalLineDraft>();
            foreach (var currency in Currencies.Where(_ => random.Next(2) == 0).DefaultIfEmpty("TRY"))
            {
                var parts = random.Next(1, 5);
                var total = 0m;
                for (var i = 0; i < parts; i++)
                {
                    var amount = random.Next(1, 1_000_000) / 100m;
                    total += amount;
                    drafts.Add(new JournalLineDraft($"1{random.Next(0, 9)}0", currency, amount, null));
                }

                drafts.Add(new JournalLineDraft("600", currency, -total, null));
            }

            var posted = Journal.Post(Guid.NewGuid(), T.Tenant, T.Today, "Rastgele", JournalSource.Manual, null, null, 0, drafts, Rates, T.Audit(), T.Now);
            Assert.True(posted.IsSuccess);
            Assert.All(posted.Value.Lines.GroupBy(l => l.Currency), g => Assert.Equal(0m, g.Sum(l => l.Amount)));

            var tampered = drafts.ToList();
            tampered[0] = tampered[0] with { Amount = tampered[0].Amount + 0.01m };
            Assert.Equal(AccountingErrors.Unbalanced, Journal.Post(Guid.NewGuid(), T.Tenant, T.Today, "Bozuk", JournalSource.Manual, null, null, 0, tampered, Rates, T.Audit(), T.Now).Error);
        }
    }
}
