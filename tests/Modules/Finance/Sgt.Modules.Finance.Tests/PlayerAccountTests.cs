using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 017 (oyuncu hesabı) alan kuralları.</summary>
public sealed class PlayerAccountTests
{
    /// <summary>Masada bol stok, günlük kazanç yok: el sonu testlerinin varsayılan bağlamı.</summary>
    internal static readonly HandContext Ample = new(1_000_000m, 0m);

    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;
    private static readonly PlayerAccountPolicy Policy = PlayerAccountPolicy.Default;
    private static readonly Guid PlayerId = CashierShiftTests.Player;
    private static readonly UserId Maker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    private static readonly UserId Checker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));

    private static AuditContext Cashier() => CashierShiftTests.Audit();

    private static AuditContext By(UserId user) => new(user, "MUDUR-1", ReasonCode.Of("DISCOUNT"), Guid.NewGuid());

    private static PlayerAccount Account() => PlayerAccount.Empty(Tenant, PlayerId);

    private static void AssertBalanced(PlayerAccountTransaction tx) =>
        Assert.All(tx.Entries.GroupBy(e => (e.Instrument, e.Currency)), g => Assert.Equal(0m, g.Sum(e => e.Amount)));

    [Fact]
    public void KK1_buy_in_moves_cash_into_drawer_and_chips_into_the_account_and_is_balanced()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();

        var tx = account.BuyIn(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 2_000m, Policy, Cashier(), Now).Value;

        Assert.Equal(2_000m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(12_000m, shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(48_000m, shift.Balance(Instrument.Chips, "TRY"));
        AssertBalanced(tx);
        Assert.Equal(2, tx.PendingChanges.Count);
    }

    [Fact]
    public void KK1_buy_in_into_plaque_needs_plaque_in_the_drawer_and_a_valid_target()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();

        Assert.Equal(FinanceErrors.InsufficientDrawer, account.BuyIn(Guid.NewGuid(), shift, Instrument.Plaque, "TRY", 100m, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.InvalidInstrument, account.BuyIn(Guid.NewGuid(), shift, Instrument.Cash, "TRY", 100m, Policy, Cashier(), Now).Error);
        Assert.Equal(0m, account.Balance(Instrument.Plaque, "TRY"));
        Assert.Equal(10_000m, shift.Balance(Instrument.Cash, "TRY"));
    }

    [Theory]
    [InlineData(0, "TRY")]
    [InlineData(-5, "TRY")]
    [InlineData(10.123, "TRY")]
    [InlineData(10, "JPY")]
    public void KK1_amounts_must_be_positive_two_decimals_and_supported(decimal amount, string currency)
    {
        Assert.True(Account().BuyIn(Guid.NewGuid(), CashierShiftTests.OpenShift(), Instrument.Chips, currency, amount, Policy, Cashier(), Now).IsFailure);
    }

    [Fact]
    public void KK1_only_the_shift_owner_can_buy_in_and_the_shift_must_be_open()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();

        Assert.Equal(FinanceErrors.NotShiftOwner, account.BuyIn(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 1m, Policy, By(Maker), Now).Error);
        shift.Close([new DrawerAmount(Instrument.Cash, "TRY", 10_000m), new DrawerAmount(Instrument.Chips, "TRY", 50_000m), new DrawerAmount(Instrument.Cash, "EUR", 500m)], null, Cashier(), Now);
        Assert.Equal(FinanceErrors.ShiftClosed, account.BuyIn(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 1m, Policy, Cashier(), Now).Error);
    }

    [Fact]
    public void KK2_plaque_exchange_swaps_plaque_for_chips_and_needs_table_and_balance()
    {
        var shift = CashierShift.Open(Guid.NewGuid(), Tenant, "KASA-1", [new DrawerAmount(Instrument.Plaque, "TRY", 50_000m)], Cashier(), Now).Value;
        var account = Account();
        account.BuyIn(Guid.NewGuid(), shift, Instrument.Plaque, "TRY", 10_000m, Policy, Cashier(), Now);

        Assert.Equal(FinanceErrors.TableRequired, account.ExchangePlaque(Guid.NewGuid(), " ", "TRY", 1m, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.AccountInsufficient, account.ExchangePlaque(Guid.NewGuid(), "BJ-1", "TRY", 10_000.01m, Policy, Cashier(), Now).Error);
        var tx = account.ExchangePlaque(Guid.NewGuid(), "bj-1", "TRY", 4_000m, Policy, Cashier(), Now).Value;

        Assert.Equal(6_000m, account.Balance(Instrument.Plaque, "TRY"));
        Assert.Equal(4_000m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal("BJ-1", tx.TableCode);
        AssertBalanced(tx);
    }

    [Fact]
    public void KK3_hand_result_changes_chips_both_ways_and_loss_cannot_exceed_the_balance()
    {
        var account = Account();
        account.BuyIn(Guid.NewGuid(), CashierShiftTests.OpenShift(), Instrument.Chips, "TRY", 1_000m, Policy, Cashier(), Now);
        var inspector = By(Maker);

        var win = account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", 250.50m, PlayerAccountTests.Ample, Policy, inspector, Now).Value;
        var loss = account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", -300m, PlayerAccountTests.Ample, Policy, inspector, Now).Value;

        Assert.Equal(950.50m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(FinanceErrors.AccountInsufficient, account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", -950.51m, PlayerAccountTests.Ample, Policy, inspector, Now).Error);
        Assert.Equal(FinanceErrors.InvalidAmount, account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", 0m, PlayerAccountTests.Ample, Policy, inspector, Now).Error);
        Assert.Equal(FinanceErrors.TableRequired, account.RecordHand(Guid.NewGuid(), null, "TRY", 1m, PlayerAccountTests.Ample, Policy, inspector, Now).Error);
        AssertBalanced(win);
        AssertBalanced(loss);
        Assert.DoesNotContain(win.Entries, e => e.Holder == AccountHolder.Drawer);
    }

    [Fact]
    public void KK4_cash_out_returns_chips_to_the_drawer_and_pays_cash_out()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        account.BuyIn(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 3_000m, Policy, Cashier(), Now);
        account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", 2_000m, PlayerAccountTests.Ample, Policy, By(Maker), Now);

        var tx = account.CashOut(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 5_000m, 0m, Policy, Cashier(), Now).Value;

        Assert.Equal(0m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(8_000m, shift.Balance(Instrument.Cash, "TRY")); // 10.000 + 3.000 − 5.000
        Assert.Equal(52_000m, shift.Balance(Instrument.Chips, "TRY"));
        AssertBalanced(tx);
    }

    [Fact]
    public void KK4_cash_out_fails_on_insufficient_account_or_drawer_cash_without_side_effects()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", 20_000m, PlayerAccountTests.Ample, Policy, By(Maker), Now);

        Assert.Equal(FinanceErrors.InsufficientDrawer, account.CashOut(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 20_000m, 0m, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.AccountInsufficient, account.CashOut(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 20_000.01m, 0m, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.AccountInsufficient, account.CashOut(Guid.NewGuid(), shift, Instrument.Plaque, "TRY", 1m, 0m, Policy, Cashier(), Now).Error);
        Assert.Equal(20_000m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(10_000m, shift.Balance(Instrument.Cash, "TRY"));
    }

    [Fact]
    public void KK5_discount_needs_a_second_person_and_credits_cash_that_can_then_be_cashed_out()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var loss = account.NetLoss(10_000m, "TRY");
        var request = account.RequestDiscount(Guid.NewGuid(), "TRY", 3_000m, "Kayıp iadesi", loss, 0m, Policy, By(Maker), Now).Value;

        Assert.Equal(0m, account.Balance(Instrument.Cash, "TRY"));
        Assert.Empty(request.Entries);
        Assert.Equal(FourEyesDecision.SameUser, account.DecideDiscount(request, true, loss, 0m, Policy, By(Maker), Now).Error);
        Assert.True(account.DecideDiscount(request, true, loss, 0m, Policy, By(Checker), Now).IsSuccess);
        Assert.Equal(3_000m, account.Balance(Instrument.Cash, "TRY"));
        AssertBalanced(request);
        Assert.Equal(30m, request.DiscountPercent);
        Assert.Equal(FourEyesDecision.AlreadyDecided, account.DecideDiscount(request, true, loss, 0m, Policy, By(Checker), Now).Error);

        var cashOut = account.CashOut(Guid.NewGuid(), shift, Instrument.Cash, "TRY", 3_000m, 0m, Policy, Cashier(), Now).Value;
        Assert.Equal(0m, account.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(7_000m, shift.Balance(Instrument.Cash, "TRY"));
        AssertBalanced(cashOut);
    }

    [Fact]
    public void KK5_discount_is_capped_at_the_facility_percentage_at_request_and_at_approval()
    {
        var account = Account();

        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.RequestDiscount(Guid.NewGuid(), "TRY", 3_000.01m, "x", 10_000m, 0m, Policy, By(Maker), Now).Error);
        Assert.Equal(FinanceErrors.NoteRequired, account.RequestDiscount(Guid.NewGuid(), "TRY", 1m, " ", 10_000m, 0m, Policy, By(Maker), Now).Error);

        var request = account.RequestDiscount(Guid.NewGuid(), "TRY", 3_000m, "x", 10_000m, 0m, Policy, By(Maker), Now).Value;
        // Onayda net kayıp azaldıysa (oyuncu kazandı) tavan yeniden hesaplanır.
        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.DecideDiscount(request, true, 9_000m, 0m, Policy, By(Checker), Now).Error);
        Assert.Equal(0m, account.Balance(Instrument.Cash, "TRY"));
        Assert.True(account.DecideDiscount(request, false, 9_000m, 0m, Policy, By(Checker), Now).IsSuccess);
        Assert.Equal(DecisionStatus.Rejected, request.Decision.Status);
    }

    [Fact]
    public void KK5_granted_and_pending_discounts_consume_the_remaining_ceiling()
    {
        var account = Account();

        Assert.True(account.RequestDiscount(Guid.NewGuid(), "TRY", 2_000m, "x", 10_000m, 1_000m, Policy, By(Maker), Now).IsSuccess);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.RequestDiscount(Guid.NewGuid(), "TRY", 2_000.01m, "x", 10_000m, 1_000m, Policy, By(Maker), Now).Error);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.RequestDiscount(Guid.NewGuid(), "TRY", 0.01m, "x", 10_000m, 3_000m, Policy, By(Maker), Now).Error);
    }

    [Fact]
    public void KK5_ceiling_percent_is_a_facility_setting_and_rounds_down()
    {
        var tight = Policy with { DiscountCeilingPercent = 10m };

        Assert.Equal(1_000m, tight.MaxDiscount(10_000m));
        Assert.Equal(3.33m, Policy.MaxDiscount(11.11m)); // 3.333 → 3.33
        Assert.Equal(0m, Policy.MaxDiscount(0m));
        Assert.Equal(0m, (Policy with { DiscountCeilingPercent = 101m }).MaxDiscount(100m));
    }

    [Fact]
    public void Net_loss_subtracts_what_is_still_on_the_table_and_is_never_negative()
    {
        var account = Account();
        account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", 4_000m, PlayerAccountTests.Ample, Policy, By(Maker), Now);

        Assert.Equal(6_000m, account.NetLoss(10_000m, "TRY"));
        Assert.Equal(0m, account.NetLoss(3_000m, "TRY"));
    }

    [Fact]
    public void KK7_single_operation_ceiling_applies_to_every_kind()
    {
        var account = Account();
        var tight = Policy with { SingleOperationCeiling = new Dictionary<string, decimal> { ["TRY"] = 1_000m } };

        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.BuyIn(Guid.NewGuid(), CashierShiftTests.OpenShift(), Instrument.Chips, "TRY", 1_000.01m, tight, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.RecordHand(Guid.NewGuid(), "BJ-1", "TRY", -1_000.01m, PlayerAccountTests.Ample, tight, By(Maker), Now).Error);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.RequestDiscount(Guid.NewGuid(), "TRY", 1_001m, "x", 100_000m, 0m, tight, By(Maker), Now).Error);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, account.BuyIn(Guid.NewGuid(), CashierShiftTests.OpenShift(), Instrument.Chips, "EUR", 1m, tight, Cashier(), Now).Error);
    }

    [Fact]
    public void KK8_is_same_request_compares_stored_values()
    {
        var shift = CashierShiftTests.OpenShift();
        var tx = Account().BuyIn(Guid.NewGuid(), shift, Instrument.Chips, "TRY", 500m, Policy, Cashier(), Now).Value;

        Assert.True(tx.IsSameRequest(PlayerId, AccountTransactionKind.BuyIn, Instrument.Chips, "try", 500m, shift.Id, null, null));
        Assert.False(tx.IsSameRequest(PlayerId, AccountTransactionKind.BuyIn, Instrument.Chips, "TRY", 501m, shift.Id, null, null));
        Assert.False(tx.IsSameRequest(PlayerId, AccountTransactionKind.CashOut, Instrument.Chips, "TRY", 500m, shift.Id, null, null));
        Assert.False(tx.IsSameRequest(Guid.NewGuid(), AccountTransactionKind.BuyIn, Instrument.Chips, "TRY", 500m, shift.Id, null, null));
    }

    [Fact]
    public void Balance_equals_the_sum_of_ledger_entries_over_a_random_session()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var rng = new Random(17);
        var all = new List<PlayerAccountTransaction>();
        for (var i = 0; i < 200; i++)
        {
            var amount = rng.Next(1, 500);
            var result = (i % 4) switch
            {
                0 => account.BuyIn(Guid.NewGuid(), shift, Instrument.Chips, "TRY", amount, Policy, Cashier(), Now),
                1 => account.RecordHand(Guid.NewGuid(), "T1", "TRY", rng.Next(0, 2) == 0 ? amount : -amount, PlayerAccountTests.Ample, Policy, By(Maker), Now),
                2 => account.CashOut(Guid.NewGuid(), shift, Instrument.Chips, "TRY", amount, 0m, Policy, Cashier(), Now),
                _ => account.RecordHand(Guid.NewGuid(), "T2", "TRY", amount, PlayerAccountTests.Ample, Policy, By(Maker), Now),
            };
            if (result.IsSuccess)
            {
                all.Add(result.Value);
            }
        }

        var playerSum = all.SelectMany(t => t.Entries).Where(e => e.Holder == AccountHolder.Player && e.Instrument == Instrument.Chips).Sum(e => e.Amount);
        Assert.Equal(playerSum, account.Balance(Instrument.Chips, "TRY"));
        Assert.True(account.Balance(Instrument.Chips, "TRY") >= 0m);
        Assert.All(all, AssertBalanced);
    }
}
