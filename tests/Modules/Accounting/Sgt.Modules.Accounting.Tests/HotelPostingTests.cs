using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Domain;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Hotel.Contracts;

namespace Sgt.Modules.Accounting.Tests;

/// <summary>Otel (S Vista) folio gelir/tahsilat/depozito otomatik yevmiyesi: eşleme yoksa askıya; tekrar çift kayıt üretmez; F&B geliri bir kez tanınır.</summary>
public sealed class HotelPostingTests
{
    private static HotelFolioChangedV1 Folio(string change, string? kind, decimal amount, Guid? entryId = null, string currency = "TRY") =>
        new(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), change, entryId ?? Guid.NewGuid(), kind, currency, amount, 0m, null, string.Empty);

    [Fact]
    public async Task Room_charge_posts_gross_split_into_net_and_configurable_tax_and_a_replay_with_a_new_event_id_posts_nothing_more()
    {
        var w = new World();
        w.Accounts.Seed(("360", AccountKind.Liability));
        await w.Approve("hotel.charge.room", "120", "600", 10m, "360");
        var entry = Guid.NewGuid();
        var consumer = new HotelFolioPostingConsumer(w.Auto, w.Inbox, w.Uow);

        await consumer.Handle(Folio("ChargePosted", "RoomCharge", 1_100m, entry), default);
        await consumer.Handle(Folio("ChargePosted", "RoomCharge", 1_100m, entry), default); // farklı olay kimliği, aynı folio kalemi

        var journal = Assert.Single(w.Journals.Items.Values);
        Assert.Equal(0m, journal.Lines.Sum(l => l.Amount)); // TRY denge
        Assert.Contains(journal.Lines, l => l.AccountCode == "120" && l.Amount == 1_100m);
        Assert.Contains(journal.Lines, l => l.AccountCode == "600" && l.Amount == -1_000m);
        Assert.Contains(journal.Lines, l => l.AccountCode == "360" && l.Amount == -100m);
    }

    [Fact]
    public async Task Payments_deposits_and_reversals_post_with_their_own_keys_and_reversals_flip_the_sides()
    {
        var w = new World();
        await w.Approve("hotel.payment.cash", "100", "120");
        await w.Approve("hotel.deposit.card", "100", "391");
        var consumer = new HotelFolioPostingConsumer(w.Auto, w.Inbox, w.Uow);

        await consumer.Handle(Folio("PaymentTaken", "Cash", 500m), default);
        await consumer.Handle(Folio("DepositTaken", "Card", 200m), default);
        await consumer.Handle(Folio("PaymentReversed", "Cash", 500m), default);

        Assert.Equal(3, w.Journals.Items.Count);
        var reversal = w.Journals.Items.Values.Single(j => j.Lines.Any(l => l.AccountCode == "100" && l.Amount == -500m));
        Assert.Contains(reversal.Lines, l => l.AccountCode == "120" && l.Amount == 500m);
        Assert.Contains(w.Journals.Items.Values, j => j.Lines.Any(l => l.AccountCode == "391" && l.Amount == -200m));
    }

    [Fact]
    public async Task Without_mappings_every_fact_goes_to_suspense_not_lost()
    {
        var w = new World();
        var consumer = new HotelFolioPostingConsumer(w.Auto, w.Inbox, w.Uow);

        await consumer.Handle(Folio("ChargePosted", "Spa", 300m), default);
        await consumer.Handle(Folio("PaymentTaken", "BankTransfer", 300m), default);
        await consumer.Handle(Folio("DepositTaken", "Cash", 100m), default);

        Assert.Empty(w.Journals.Items);
        Assert.Equal(3, w.Suspense.Items.Count);
        Assert.All(w.Suspense.Items.Values, s => Assert.Equal(SuspenseReason.Unmapped, s.Reason));
    }

    [Fact]
    public async Task Food_and_beverage_folio_charges_are_not_recognized_again_as_revenue_so_fb_income_is_booked_once()
    {
        var w = new World();
        await w.Approve("fb.room_charge", "120", "600");
        await w.Approve("hotel.charge.room", "120", "600");
        var tab = Guid.NewGuid();
        var payment = Guid.NewGuid();

        await new FbRoomChargePostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(
            new FbRoomChargeRequestedV1(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), tab, payment, "101", "TRY", 400m), default);
        var folio = new HotelFolioPostingConsumer(w.Auto, w.Inbox, w.Uow);
        await folio.Handle(Folio("ChargePosted", "FoodBeverage", 400m, payment), default); // aynı satış folio'ya düştü
        await folio.Handle(Folio("ChargeReversed", "FoodBeverage", 400m), default);

        Assert.Single(w.Journals.Items);
        Assert.Empty(w.Suspense.Items);
    }

    [Fact]
    public async Task Non_value_changes_post_nothing()
    {
        var w = new World();
        var consumer = new HotelFolioPostingConsumer(w.Auto, w.Inbox, w.Uow);

        foreach (var change in new[] { "Opened", "Closed", "ReversalRequested", "ReversalApproved", "ReversalRejected" })
        {
            await consumer.Handle(Folio(change, null, 0m) with { EntryId = null }, default);
        }

        Assert.Empty(w.Journals.Items);
        Assert.Empty(w.Suspense.Items);
    }

    [Theory]
    [InlineData("JPY", 100)]
    [InlineData("EURO", 100)]
    [InlineData("", 100)]
    [InlineData("TRY", 10.123)]
    public async Task Malformed_events_are_suspended_never_thrown(string currency, double amount)
    {
        var w = new World();
        await w.Approve("hotel.payment.cash", "100", "120");

        await new HotelFolioPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(Folio("PaymentTaken", "Cash", (decimal)amount, currency: currency), default);

        Assert.Empty(w.Journals.Items);
        Assert.NotEmpty(w.Suspense.Items);
    }

    [Fact]
    public void Source_keys_are_in_the_catalog_for_mapping_proposals()
    {
        var catalog = new World().Catalog;

        Assert.True(catalog.Contains("hotel.charge.room"));
        Assert.True(catalog.Contains("hotel.deposit.cash"));
        Assert.True(catalog.Contains("hotel.payment.comp"));
        Assert.False(catalog.Contains("hotel.charge.food_beverage")); // F&B geliri fb.room_charge ile bir kez
    }
}
