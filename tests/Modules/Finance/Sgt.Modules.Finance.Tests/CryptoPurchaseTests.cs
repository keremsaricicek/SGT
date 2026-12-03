using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 018 (kripto alımı) alan kuralları.</summary>
public sealed class CryptoPurchaseTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;
    private static readonly CryptoPolicy Policy = CryptoPolicy.Default;
    private static readonly Guid PlayerId = CashierShiftTests.Player;
    private static readonly UserId Manager = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));

    private static AuditContext Cashier() => CashierShiftTests.Audit();

    private static AuditContext By(UserId user) => new(user, "MUDUR-1", ReasonCode.Of("CRYPTO"), Guid.NewGuid());

    private static PlayerAccount Account() => PlayerAccount.Empty(Tenant, PlayerId);

    private static Result<CryptoPurchase> Request(
        PlayerAccount account, CashierShift shift, string network = "btc", string? reference = "TX-1", decimal crypto = 0.01m, decimal rate = 2_000_000m,
        Instrument target = Instrument.Chips) =>
        CryptoPurchase.Request(Guid.NewGuid(), account, shift, target, network, reference, crypto, rate, "TRY", 1_000_000m, Policy, Cashier(), Now);

    [Fact]
    public void KK5_request_computes_amount_rounds_down_and_validates_network_reference_amounts_and_ceiling()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();

        var purchase = Request(account, shift).Value;
        var rounded = Request(account, shift, crypto: 0.00000003m, rate: 100_000m).IsFailure;

        Assert.Equal("BTC", purchase.Network);
        Assert.Equal(20_000m, purchase.Amount);
        Assert.Equal(0m, account.Balance(Instrument.Chips, "TRY"));
        Assert.True(rounded);
        Assert.Equal(0.33m, Request(account, shift, crypto: 0.0033m, rate: 100m).Value.Amount);
        Assert.Equal(FinanceErrors.UnsupportedNetwork, Request(account, shift, network: "DOGE").Error);
        Assert.Equal(FinanceErrors.TxReferenceRequired, Request(account, shift, reference: " ").Error);
        Assert.Equal(FinanceErrors.TxReferenceRequired, Request(account, shift, reference: new string('x', 101)).Error);
        Assert.Equal(FinanceErrors.InvalidCryptoAmount, Request(account, shift, crypto: 0m).Error);
        Assert.Equal(FinanceErrors.InvalidCryptoAmount, Request(account, shift, crypto: 0.123456789m).Error);
        Assert.Equal(FinanceErrors.InvalidCryptoAmount, Request(account, shift, rate: -1m).Error);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, Request(account, shift, crypto: 3m, rate: 2_000_000m).Error);
        Assert.Equal(FinanceErrors.InvalidInstrument, Request(account, shift, target: Instrument.Cash).Error);
        Assert.Equal(FinanceErrors.InsufficientDrawer, Request(account, shift, crypto: 30m, rate: 2_000m).Error);
    }

    [Fact]
    public void KK6_four_eyes_approval_credits_the_account_and_stores_the_current_try_equivalent()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var purchase = Request(account, shift, crypto: 0.01m, rate: 2_000_000m).Value;

        Assert.Equal(FourEyesDecision.SameUser, purchase.Decide(account, shift, true, 20_000m, Policy, Cashier(), Now).Error);
        Assert.Equal(FinanceErrors.RateUnavailable, purchase.Decide(account, shift, true, 0m, Policy, By(Manager), Now).Error);
        var posted = purchase.Decide(account, shift, true, 20_500m, Policy, By(Manager), Now).Value!;

        Assert.Equal(20_000m, account.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(30_000m, shift.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(20_500m, purchase.ApprovedTryEquivalent);
        Assert.Equal(1_000_000m, purchase.TryEquivalent);
        Assert.Equal(AccountTransactionKind.CryptoPurchase, posted.Kind);
        Assert.Equal(purchase.TransactionId, posted.Id);
        Assert.All(posted.Entries.GroupBy(e => (e.Instrument, e.Currency)), g => Assert.Equal(0m, g.Sum(e => e.Amount)));
        Assert.Equal(FourEyesDecision.AlreadyDecided, purchase.Decide(account, shift, true, 1m, Policy, By(Manager), Now).Error);
        Assert.Equal([CryptoChangeKind.Requested, CryptoChangeKind.Approved], purchase.PendingChanges.Select(c => c.Kind));
    }

    [Fact]
    public void KK6_reject_writes_nothing_and_approval_rereads_the_drawer()
    {
        var shift = CashierShiftTests.OpenShift();
        var account = Account();
        var rejected = Request(account, shift, crypto: 0.01m).Value;
        Assert.Null(rejected.Decide(account, shift, false, 1m, Policy, By(Manager), Now).Value);
        Assert.Equal(DecisionStatus.Rejected, rejected.Decision.Status);
        Assert.Equal(0m, account.Balance(Instrument.Chips, "TRY"));

        var big = Request(account, shift, crypto: 25m, rate: 2_000m).Value;
        shift.SellChips(Guid.NewGuid(), PlayerId, Money.Of(1m, "TRY"), Cashier(), Now);
        Assert.Equal(FinanceErrors.InsufficientDrawer, big.Decide(account, shift, true, 1m, Policy, By(Manager), Now).Error);
        Assert.True(big.Decision.IsPending);
    }
}
