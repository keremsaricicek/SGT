using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 015 (ana kasa) ve Spec 016 (çekmece devri) alan kuralları.</summary>
public sealed class VaultOperationTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;
    private static readonly VaultPolicy Policy = VaultPolicy.Default;
    private static readonly UserId Maker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    private static readonly UserId Checker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));

    internal static AuditContext By(UserId user) => new(user, "ANAKASA-1", ReasonCode.Of("VAULT"), Guid.NewGuid());

    internal static DrawerAmount Line(Instrument i, string c, decimal a) => new(i, c, a);

    internal static VaultOperation Approved(Vault vault, VaultOperationKind kind, CashierShift? shift, params DrawerAmount[] lines)
    {
        var op = VaultOperation.Request(Guid.NewGuid(), vault, shift, kind, lines, "test", Policy, By(Maker), Now).Value;
        Assert.True(op.Decide(vault, shift, true, Policy, By(Checker), Now).IsSuccess);
        return op;
    }

    [Fact]
    public void KK3_external_in_is_pending_until_a_second_person_approves()
    {
        var vault = Vault.Empty(Tenant);
        var op = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "TRY", 1_000m)], "Banka çekimi", Policy, By(Maker), Now).Value;

        Assert.Equal(0m, vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(FourEyesDecision.SameUser, op.Decide(vault, null, true, Policy, By(Maker), Now).Error);
        Assert.True(op.Decide(vault, null, true, Policy, By(Checker), Now).IsSuccess);
        Assert.Equal(1_000m, vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(FourEyesDecision.AlreadyDecided, op.Decide(vault, null, true, Policy, By(Checker), Now).Error);
    }

    [Fact]
    public void KK3_ledger_is_balanced_per_currency_and_plaque_is_kept_apart_from_chips()
    {
        var vault = Vault.Empty(Tenant);
        var op = Approved(vault, VaultOperationKind.ExternalIn, null, Line(Instrument.Plaque, "EUR", 5_000m), Line(Instrument.Chips, "EUR", 2_000m), Line(Instrument.Cash, "TRY", 10m));

        Assert.All(op.Entries.GroupBy(e => e.Currency), g => Assert.Equal(0m, g.Sum(e => e.Amount)));
        Assert.Equal(5_000m, vault.Balance(Instrument.Plaque, "EUR"));
        Assert.Equal(2_000m, vault.Balance(Instrument.Chips, "EUR"));
    }

    [Fact]
    public void KK3_reject_changes_nothing_and_external_out_cannot_overdraw_at_request_or_approval()
    {
        var vault = Vault.Empty(Tenant);
        Approved(vault, VaultOperationKind.ExternalIn, null, Line(Instrument.Cash, "TRY", 1_000m));

        Assert.Equal(FinanceErrors.InsufficientVault,
            VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalOut, [Line(Instrument.Cash, "TRY", 1_000.01m)], "x", Policy, By(Maker), Now).Error);

        var first = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalOut, [Line(Instrument.Cash, "TRY", 800m)], "x", Policy, By(Maker), Now).Value;
        var second = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalOut, [Line(Instrument.Cash, "TRY", 800m)], "x", Policy, By(Maker), Now).Value;
        Assert.True(first.Decide(vault, null, true, Policy, By(Checker), Now).IsSuccess);
        Assert.Equal(FinanceErrors.InsufficientVault, second.Decide(vault, null, true, Policy, By(Checker), Now).Error);
        Assert.True(second.Decide(vault, null, false, Policy, By(Checker), Now).IsSuccess);
        Assert.Equal(200m, vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(DecisionStatus.Rejected, second.Decision.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.001)]
    public void KK1_amount_must_be_positive_with_two_decimals(double amount) =>
        Assert.Equal(FinanceErrors.InvalidAmount,
            VaultOperation.Request(Guid.NewGuid(), Vault.Empty(Tenant), null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "TRY", (decimal)amount)], "x", Policy, By(Maker), Now).Error);

    [Fact]
    public void KK1_lines_currency_and_note_are_validated()
    {
        var vault = Vault.Empty(Tenant);
        Error? Fail(IEnumerable<DrawerAmount> lines, string? note) =>
            VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, lines, note, Policy, By(Maker), Now).Error;

        Assert.Equal(FinanceErrors.LinesRequired, Fail([], "x"));
        Assert.Equal(FinanceErrors.LinesRequired, Fail([Line(Instrument.Cash, "TRY", 1m), Line(Instrument.Cash, "try", 2m)], "x"));
        Assert.Equal(FinanceErrors.UnsupportedCurrency, Fail([Line(Instrument.Cash, "JPY", 1m)], "x"));
        Assert.Equal(FinanceErrors.NoteRequired, Fail([Line(Instrument.Cash, "TRY", 1m)], "  "));
    }

    [Fact]
    public void KK2_single_operation_ceiling_is_enforced_at_request_and_at_approval()
    {
        var vault = Vault.Empty(Tenant);
        Assert.Equal(FinanceErrors.AmountAboveCeiling,
            VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "EUR", 150_000.01m)], "x", Policy, By(Maker), Now).Error);

        var op = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "EUR", 100_000m)], "x", Policy, By(Maker), Now).Value;
        var tightened = new VaultPolicy(new Dictionary<string, decimal> { ["EUR"] = 50_000m }, Policy.ExternalApprovalThreshold);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, op.Decide(vault, null, true, tightened, By(Checker), Now).Error);
    }

    [Fact]
    public void KK4_below_threshold_external_operation_completes_with_one_person_but_default_is_always_four_eyes()
    {
        var relaxed = new VaultPolicy(Policy.SingleOperationCeiling, new Dictionary<string, decimal> { ["TRY"] = 1_000m });
        var vault = Vault.Empty(Tenant);

        var small = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "TRY", 999m)], "x", relaxed, By(Maker), Now).Value;
        var big = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "TRY", 1_000m)], "x", relaxed, By(Maker), Now).Value;
        var dflt = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "TRY", 1m)], "x", Policy, By(Maker), Now).Value;

        Assert.False(small.SecondApprovalRequired);
        Assert.Equal(DecisionStatus.Approved, small.Decision.Status);
        Assert.True(big.SecondApprovalRequired);
        Assert.True(dflt.SecondApprovalRequired);
        Assert.Equal(999m, vault.Balance(Instrument.Cash, "TRY"));
    }

    [Fact]
    public void KK5_count_records_variance_without_changing_stock_and_needs_second_person()
    {
        var vault = Vault.Empty(Tenant);
        Approved(vault, VaultOperationKind.ExternalIn, null, Line(Instrument.Chips, "TRY", 1_000m));
        var count = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.Count, [Line(Instrument.Chips, "TRY", 990m), Line(Instrument.Cash, "USD", 5m)], "Sayım", Policy, By(Maker), Now).Value;

        Assert.Equal(FourEyesDecision.SameUser, count.Decide(vault, null, true, Policy, By(Maker), Now).Error);
        Assert.True(count.Decide(vault, null, true, Policy, By(Checker), Now).IsSuccess);

        Assert.Contains(count.CountResults, r => r.Instrument == Instrument.Chips && r.Currency == "TRY" && r.Expected == 1_000m && r.Counted == 990m && r.Variance == -10m);
        Assert.Contains(count.CountResults, r => r.Instrument == Instrument.Cash && r.Currency == "USD" && r.Variance == 5m);
        Assert.Equal(1_000m, vault.Balance(Instrument.Chips, "TRY"));
        Assert.Empty(count.Entries);
    }

    [Fact]
    public void KK1_drawer_kinds_need_a_shift_and_other_kinds_must_not_have_one()
    {
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();

        Assert.Equal(FinanceErrors.ShiftRequired,
            VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.DrawerIssue, [Line(Instrument.Cash, "TRY", 1m)], "x", Policy, By(Maker), Now).Error);
        Assert.Equal(FinanceErrors.ShiftNotAllowed,
            VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "TRY", 1m)], "x", Policy, By(Maker), Now).Error);
    }

    [Fact]
    public void Spec016_issue_moves_value_from_vault_to_drawer_in_one_step()
    {
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();
        Approved(vault, VaultOperationKind.ExternalIn, null, Line(Instrument.Cash, "TRY", 20_000m));

        var issue = VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerIssue, [Line(Instrument.Cash, "TRY", 5_000m)], "Dolum", Policy, By(Maker), Now).Value;
        Assert.Equal(20_000m, vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(10_000m, shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(FourEyesDecision.SameUser, issue.Decide(vault, shift, true, Policy, By(Maker), Now).Error);
        Assert.True(issue.Decide(vault, shift, true, Policy, By(Checker), Now).IsSuccess);

        Assert.Equal(15_000m, vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(15_000m, shift.Balance(Instrument.Cash, "TRY"));
        Assert.All(issue.Entries.GroupBy(e => e.Currency), g => Assert.Equal(0m, g.Sum(e => e.Amount)));
        Assert.Contains(shift.BalanceKeys(), k => k == (Instrument.Cash, "TRY"));
    }

    [Fact]
    public void Spec016_issue_is_refused_when_vault_is_short_and_return_when_drawer_is_short()
    {
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();

        Assert.Equal(FinanceErrors.InsufficientVault,
            VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerIssue, [Line(Instrument.Cash, "TRY", 1m)], "x", Policy, By(Maker), Now).Error);
        Assert.Equal(FinanceErrors.InsufficientDrawer,
            VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerReturn, [Line(Instrument.Cash, "TRY", 10_000.01m)], "x", Policy, By(Maker), Now).Error);
    }

    [Fact]
    public void Spec016_return_moves_value_back_and_drawer_spent_meanwhile_blocks_approval()
    {
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();
        var give = VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerReturn, [Line(Instrument.Cash, "TRY", 4_000m)], "İade", Policy, By(Maker), Now).Value;
        var competing = VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerReturn, [Line(Instrument.Cash, "TRY", 7_000m)], "İade", Policy, By(Maker), Now).Value;

        // Çekmece sahibi (vardiya kasiyeri) onaylayan olarak bilgisi dahilindedir.
        Assert.True(give.Decide(vault, shift, true, Policy, CashierShiftTests.Audit(), Now).IsSuccess);
        Assert.Equal(6_000m, shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(4_000m, vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(FinanceErrors.InsufficientDrawer, competing.Decide(vault, shift, true, Policy, CashierShiftTests.Audit(), Now).Error);
    }

    [Fact]
    public void Drawer_return_needs_the_shift_owner_as_requester_or_approver()
    {
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();
        var byOthers = VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerReturn, [Line(Instrument.Cash, "TRY", 1_000m)], "İade", Policy, By(Maker), Now).Value;
        var byOwner = VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerReturn, [Line(Instrument.Cash, "TRY", 1_000m)], "İade", Policy, CashierShiftTests.Audit(), Now).Value;

        // İki yetkili kişi yeterli değil: çekmece sahibi bilgisi dışında değer çıkamaz (veri sağlığı/finans denetimi).
        Assert.Equal(FinanceErrors.DrawerReturnNeedsOwner, byOthers.Decide(vault, shift, true, Policy, By(Checker), Now).Error);
        Assert.True(byOthers.Decision.IsPending);
        Assert.Equal(10_000m, shift.Balance(Instrument.Cash, "TRY"));
        Assert.True(byOthers.Decide(vault, shift, false, Policy, By(Checker), Now).IsSuccess); // red serbest
        Assert.True(byOwner.Decide(vault, shift, true, Policy, By(Checker), Now).IsSuccess); // sahip isteyen
    }

    [Fact]
    public void Spec016_closed_shift_blocks_approval_but_request_can_still_be_rejected()
    {
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();
        Approved(vault, VaultOperationKind.ExternalIn, null, Line(Instrument.Cash, "TRY", 1_000m));
        var issue = VaultOperation.Request(Guid.NewGuid(), vault, shift, VaultOperationKind.DrawerIssue, [Line(Instrument.Cash, "TRY", 500m)], "x", Policy, By(Maker), Now).Value;
        shift.Close([new DrawerAmount(Instrument.Cash, "TRY", 10_000m), new DrawerAmount(Instrument.Chips, "TRY", 50_000m), new DrawerAmount(Instrument.Cash, "EUR", 500m)], null, CashierShiftTests.Audit(), Now);

        Assert.Equal(FinanceErrors.ShiftClosed, issue.Decide(vault, shift, true, Policy, By(Checker), Now).Error);
        Assert.True(issue.Decide(vault, shift, false, Policy, By(Checker), Now).IsSuccess);
        Assert.Equal(1_000m, vault.Balance(Instrument.Cash, "TRY"));
    }

    [Fact]
    public void Spec016_shift_close_expected_balance_includes_custody()
    {
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();
        Approved(vault, VaultOperationKind.ExternalIn, null, Line(Instrument.Chips, "GBP", 3_000m));
        Approved(vault, VaultOperationKind.DrawerIssue, shift, Line(Instrument.Chips, "GBP", 3_000m));

        var close = shift.Close([new DrawerAmount(Instrument.Cash, "TRY", 10_000m), new DrawerAmount(Instrument.Chips, "TRY", 50_000m), new DrawerAmount(Instrument.Cash, "EUR", 500m), new DrawerAmount(Instrument.Chips, "GBP", 3_000m)], null, CashierShiftTests.Audit(), Now);

        Assert.True(close.IsSuccess);
        Assert.Contains(shift.ClosingCounts, c => c.Instrument == Instrument.Chips && c.Currency == "GBP" && c.Expected == 3_000m && c.Variance == 0m);
    }

    [Fact]
    public void Property_vault_balance_equals_sum_of_vault_ledger_and_drawer_equals_opening_plus_custody()
    {
        var rng = new Random(2026);
        var vault = Vault.Empty(Tenant);
        var shift = CashierShiftTests.OpenShift();
        var ops = new List<VaultOperation>();
        var kinds = new[] { VaultOperationKind.ExternalIn, VaultOperationKind.ExternalOut, VaultOperationKind.DrawerIssue, VaultOperationKind.DrawerReturn };
        for (var i = 0; i < 200; i++)
        {
            var kind = kinds[rng.Next(kinds.Length)];
            var line = Line(rng.Next(2) == 0 ? Instrument.Cash : Instrument.Plaque, i % 2 == 0 ? "TRY" : "EUR", rng.Next(1, 5_000));
            var transfer = kind is VaultOperationKind.DrawerIssue or VaultOperationKind.DrawerReturn;
            var request = VaultOperation.Request(Guid.NewGuid(), vault, transfer ? shift : null, kind, [line], "p", Policy, By(Maker), Now);
            if (request.IsSuccess && request.Value.Decide(vault, transfer ? shift : null, true, Policy, By(Checker), Now).IsSuccess)
            {
                ops.Add(request.Value);
            }
        }

        var entries = ops.SelectMany(o => o.Entries).ToList();
        Assert.NotEmpty(ops);
        foreach (var ((instrument, currency), balance) in vault.Balances)
        {
            Assert.True(balance >= 0m);
            Assert.Equal(entries.Where(e => e.Account == LedgerAccount.Vault && e.Instrument == instrument && e.Currency == currency).Sum(e => e.Amount), balance);
        }

        Assert.All(entries.GroupBy(e => (e.Currency, e.Instrument)), g => Assert.Equal(0m, g.Sum(e => e.Amount)));
        Assert.Equal(
            10_000m + entries.Where(e => e.Account == LedgerAccount.Drawer && e.Instrument == Instrument.Cash && e.Currency == "TRY").Sum(e => e.Amount),
            shift.Balance(Instrument.Cash, "TRY"));
    }

    [Fact]
    public void Audit_changes_carry_actor_and_kind_for_request_and_decision()
    {
        var vault = Vault.Empty(Tenant);
        var op = VaultOperation.Request(Guid.NewGuid(), vault, null, VaultOperationKind.ExternalIn, [Line(Instrument.Cash, "TRY", 1m)], "x", Policy, By(Maker), Now).Value;
        op.Decide(vault, null, false, Policy, By(Checker), Now);

        Assert.Equal([VaultChangeKind.Requested, VaultChangeKind.Rejected], op.PendingChanges.Select(c => c.Kind));
        Assert.Equal(Maker, op.PendingChanges[0].Audit.Actor);
        Assert.Equal(Checker, op.PendingChanges[1].Audit.Actor);
    }
}
