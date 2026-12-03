using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 018 (marker) alan kuralları.</summary>
public sealed class MarkerTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;
    private static readonly DateOnly Today = new(2026, 10, 26);
    private static readonly MarkerPolicy Policy = MarkerPolicy.Default;
    private static readonly Guid PlayerId = CashierShiftTests.Player;
    private static readonly UserId Manager = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));

    private static AuditContext Cashier() => CashierShiftTests.Audit();

    private static AuditContext By(UserId user) => new(user, "MUDUR-1", ReasonCode.Of("MARKER"), Guid.NewGuid());

    private static PlayerAccount Account() => PlayerAccount.Empty(Tenant, PlayerId);

    private static Marker Request(PlayerAccount account, CashierShift shift, decimal amount = 10_000m, int days = 14) =>
        Marker.Request(Guid.NewGuid(), account, shift, "TRY", amount, Today.AddDays(days), "Oyuncu kredisi", Today, Policy, Cashier(), Now).Value;

    private static Marker Open(PlayerAccount account, CashierShift shift, decimal amount = 10_000m)
    {
        var marker = Request(account, shift, amount);
        Assert.True(marker.Decide(account, shift, true, Today, Policy, By(Manager), Now).IsSuccess);
        return marker;
    }

    [Fact]
    public void KK1_request_writes_no_ledger_and_validates_amount_ceiling_note_due_date_and_drawer()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();

        var marker = Request(account, shift);

        Assert.Equal(MarkerStatus.Pending, marker.Status);
        Assert.Equal(0m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(50_000m, shift.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(FinanceErrors.AmountAboveCeiling, Marker.Request(Guid.NewGuid(), account, shift, "TRY", 2_000_000.01m, Today.AddDays(5), "n", Today, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.InvalidAmount, Marker.Request(Guid.NewGuid(), account, shift, "TRY", 10.005m, Today.AddDays(5), "n", Today, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.NoteRequired, Marker.Request(Guid.NewGuid(), account, shift, "TRY", 10m, Today.AddDays(5), " ", Today, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.InvalidDueDate, Marker.Request(Guid.NewGuid(), account, shift, "TRY", 10m, Today, "n", Today, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.InvalidDueDate, Marker.Request(Guid.NewGuid(), account, shift, "TRY", 10m, Today.AddDays(61), "n", Today, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.InsufficientDrawer, Marker.Request(Guid.NewGuid(), account, shift, "TRY", 50_000.01m, Today.AddDays(5), "n", Today, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.UnsupportedCurrency, Marker.Request(Guid.NewGuid(), account, shift, "JPY", 10m, Today.AddDays(5), "n", Today, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.NotShiftOwner, Marker.Request(Guid.NewGuid(), account, shift, "TRY", 10m, Today.AddDays(5), "n", Today, Policy, By(Manager), Now).Error);
    }

    [Fact]
    public void KK2_four_eyes_decision_moves_chips_from_drawer_to_player_and_reject_writes_nothing()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var marker = Request(account, shift);

        Assert.Equal(FourEyesDecision.SameUser, marker.Decide(account, shift, true, Today, Policy, Cashier(), Now).Error);
        var posted = marker.Decide(account, shift, true, Today, Policy, By(Manager), Now).Value!;

        Assert.Equal(MarkerStatus.Open, marker.Status);
        Assert.Equal(10_000m, marker.Outstanding);
        Assert.Equal(10_000m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(40_000m, shift.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(AccountTransactionKind.MarkerIssue, posted.Kind);
        Assert.Equal(marker.IssueTransactionId, posted.Id);
        Assert.All(posted.Entries.GroupBy(e => (e.Instrument, e.Currency)), g => Assert.Equal(0m, g.Sum(e => e.Amount)));
        Assert.Equal(FourEyesDecision.AlreadyDecided, marker.Decide(account, shift, true, Today, Policy, By(Manager), Now).Error);

        var rejected = Request(account, shift, 500m);
        Assert.Null(rejected.Decide(account, shift, false, Today, Policy, By(Manager), Now).Value);
        Assert.Equal(MarkerStatus.Rejected, rejected.Status);
        Assert.Equal(10_000m, account.Balance(Instrument.Chips, "TRY"));
    }

    [Fact]
    public void KK2_approval_rereads_due_date_drawer_and_shift()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var late = Request(account, shift, days: 1);
        Assert.Equal(FinanceErrors.InvalidDueDate, late.Decide(account, shift, true, Today.AddDays(2), Policy, By(Manager), Now).Error);
        Assert.Equal(FinanceErrors.ShiftNotFound, late.Decide(account, null, true, Today, Policy, By(Manager), Now).Error);

        var big = Request(account, shift, 50_000m);
        shift.SellChips(Guid.NewGuid(), PlayerId, Money.Of(1m, "TRY"), Cashier(), Now);
        Assert.Equal(FinanceErrors.InsufficientDrawer, big.Decide(account, shift, true, Today, Policy, By(Manager), Now).Error);
        Assert.Equal(MarkerStatus.Pending, big.Status);
        Assert.Equal(0m, account.Balance(Instrument.Chips, "TRY"));
    }

    [Fact]
    public void KK3_repayment_in_cash_or_chips_reduces_outstanding_partially_and_cannot_exceed_it()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var marker = Open(account, shift);

        var cash = marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 4_000m, Cashier(), Now).Value;
        var chips = marker.Repay(Guid.NewGuid(), account, shift, Instrument.Chips, 3_000m, Cashier(), Now).Value;

        Assert.Equal(3_000m, marker.Outstanding);
        Assert.Equal(7_000m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(14_000m, shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(AccountTransactionKind.MarkerRepayment, cash.Kind);
        Assert.All(new[] { cash, chips }, tx => Assert.All(tx.Entries.GroupBy(e => (e.Instrument, e.Currency)), g => Assert.Equal(0m, g.Sum(e => e.Amount))));
        Assert.Equal(FinanceErrors.RepaymentExceedsOutstanding, marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 3_000.01m, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.InvalidInstrument, marker.Repay(Guid.NewGuid(), account, shift, Instrument.Plaque, 1m, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.InvalidAmount, marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 0m, Cashier(), Now).Error);

        Assert.True(marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 3_000m, Cashier(), Now).IsSuccess);
        Assert.Equal(MarkerStatus.Settled, marker.Status);
        Assert.Equal(FinanceErrors.MarkerNotOpen, marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 1m, Cashier(), Now).Error);
    }

    [Fact]
    public void KK3_chip_repayment_needs_account_balance_and_an_open_shift_owner_and_pending_marker_is_not_open()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var pending = Request(account, shift);
        Assert.Equal(FinanceErrors.MarkerNotOpen, pending.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 1m, Cashier(), Now).Error);

        var marker = Open(account, shift);
        account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", -9_500m, PlayerAccountTests.Ample, PlayerAccountPolicy.Default, By(Manager), Now);
        Assert.Equal(FinanceErrors.AccountInsufficient, marker.Repay(Guid.NewGuid(), account, shift, Instrument.Chips, 600m, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.NotShiftOwner, marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 1m, By(Manager), Now).Error);
        Assert.Equal(10_000m, marker.Outstanding);
    }

    [Fact]
    public void KK3_overdue_is_derived_from_due_date_and_outstanding()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var marker = Open(account, shift);

        Assert.False(marker.IsOverdue(Today.AddDays(14)));
        Assert.True(marker.IsOverdue(Today.AddDays(15)));
        marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 10_000m, Cashier(), Now);
        Assert.False(marker.IsOverdue(Today.AddDays(30)));
    }

    [Fact]
    public void KK10_every_step_records_an_audited_change_with_outstanding()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var marker = Request(account, shift);
        marker.Decide(account, shift, true, Today, Policy, By(Manager), Now);
        marker.Repay(Guid.NewGuid(), account, shift, Instrument.Cash, 2_500m, Cashier(), Now);

        Assert.Equal([MarkerChangeKind.Requested, MarkerChangeKind.Approved, MarkerChangeKind.Repaid], marker.PendingChanges.Select(c => c.Kind));
        Assert.Equal(Manager, marker.PendingChanges[1].Audit.Actor);
        Assert.Equal(10_000m, marker.PendingChanges[1].OutstandingAfter);
        Assert.Equal(2_500m, marker.PendingChanges[2].RepaymentAmount);
        Assert.Equal(7_500m, marker.PendingChanges[2].OutstandingAfter);
        Assert.Single(marker.NewRepayments);
    }

    [Fact]
    public void Property_outstanding_equals_principal_minus_repayments_and_ledger_stays_balanced()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var marker = Open(account, shift, 1_000m);
        var rng = new Random(7);
        var paid = 0m;
        for (var i = 0; i < 40 && marker.Status == MarkerStatus.Open; i++)
        {
            var amount = Math.Round((decimal)rng.Next(1, 20000) / 100m, 2);
            var instrument = i % 2 == 0 ? Instrument.Cash : Instrument.Chips;
            if (marker.Repay(Guid.NewGuid(), account, shift, instrument, amount, Cashier(), Now).IsSuccess)
            {
                paid += amount;
            }

            Assert.Equal(1_000m - paid, marker.Outstanding);
            Assert.Equal(paid, marker.Repaid);
        }
    }
}
