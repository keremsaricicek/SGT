using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Tests;

public sealed class DomainTests
{
    private static MenuItem Item(decimal price = 100m, string currency = "TRY", decimal tax = 0m) =>
        MenuItem.Define(Guid.NewGuid(), T.Tenant, "Burger", "Yemek", Money.Of(price, currency), tax, T.Audit(), T.Now).Value;

    private static Tab OpenTab(string currency = "TRY") =>
        Tab.Open(Guid.NewGuid(), T.Tenant, Guid.NewGuid(), "Masa 4", currency, null, T.Audit(), T.Now).Value;

    [Theory]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(10.005, false)]
    [InlineData(10.5, true)]
    public void KK2_price_must_be_positive_with_two_decimals(double price, bool ok) =>
        Assert.Equal(ok, MenuItem.Define(Guid.NewGuid(), T.Tenant, "Çay", "İçecek", Money.Of((decimal)price, "TRY"), 0m, T.Audit(), T.Now).IsSuccess);

    [Fact]
    public void KK2_unsupported_currency_and_bad_tax_rate_are_refused()
    {
        Assert.Equal(FbErrors.UnsupportedCurrency, MenuItem.Define(Guid.NewGuid(), T.Tenant, "x", "y", Money.Of(1m, "JPY"), 0m, T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidTaxRate, MenuItem.Define(Guid.NewGuid(), T.Tenant, "x", "y", Money.Of(1m, "TRY"), 101m, T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidTaxRate, MenuItem.Define(Guid.NewGuid(), T.Tenant, "x", "y", Money.Of(1m, "TRY"), 8.123m, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void KK2_price_change_is_audited_with_before_and_after_and_line_keeps_snapshot()
    {
        var item = Item(100m, tax: 10m);
        var tab = OpenTab();
        var line = tab.AddLine(Guid.NewGuid(), item, 2, T.Audit(), T.Now).Value;

        var changed = item.ChangePrice(Money.Of(150m, "TRY"), 20m, T.Audit(), T.Now);

        Assert.True(changed.IsSuccess);
        Assert.Equal(200m, line.Total);
        Assert.Equal(100m, tab.Lines[0].UnitPrice.Amount);
        Assert.Contains(item.PendingChanges, c => c.Kind == "ItemPriceChanged" && c.Detail.Contains("100", StringComparison.Ordinal) && c.Detail.Contains("150", StringComparison.Ordinal));
    }

    [Fact]
    public void Tax_is_informational_gross_times_rate_over_hundred_plus_rate_rounded_away_from_zero()
    {
        var tab = OpenTab();
        tab.AddLine(Guid.NewGuid(), Item(110m, tax: 10m), 1, T.Audit(), T.Now);
        tab.AddLine(Guid.NewGuid(), Item(1.05m, tax: 5m), 1, T.Audit(), T.Now);

        Assert.Equal(10m + 0.05m, tab.TaxTotal);
        Assert.Equal(111.05m, tab.Total);
    }

    [Fact]
    public void KK4_line_needs_open_tab_active_item_same_currency_and_valid_quantity()
    {
        var tab = OpenTab();
        var inactive = Item();
        inactive.SetActive(false, T.Audit(), T.Now);

        Assert.Equal(FbErrors.InvalidQuantity, tab.AddLine(Guid.NewGuid(), Item(), 0, T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidQuantity, tab.AddLine(Guid.NewGuid(), Item(), 1000, T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.ItemInactive, tab.AddLine(Guid.NewGuid(), inactive, 1, T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.CurrencyMismatch, tab.AddLine(Guid.NewGuid(), Item(currency: "EUR"), 1, T.Audit(), T.Now).Error);

        tab.Close([], T.Audit(), T.Now);
        Assert.Equal(FbErrors.TabClosed, tab.AddLine(Guid.NewGuid(), Item(), 1, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void KK5_void_needs_a_different_approver_and_adds_a_linked_negative_line_once()
    {
        var tab = OpenTab();
        var waiter = UserId.New();
        var line = tab.AddLine(Guid.NewGuid(), Item(100m), 2, T.Audit(waiter), T.Now).Value;
        var request = Guid.NewGuid();

        Assert.True(tab.RequestVoid(request, line.Id, "Yanlış sipariş", T.Audit(waiter), T.Now).IsSuccess);
        Assert.Equal(FbErrors.LineNotVoidable, tab.RequestVoid(Guid.NewGuid(), line.Id, "Tekrar", T.Audit(waiter), T.Now).Error);
        Assert.Equal(FourEyesDecision.SameUser, tab.DecideVoid(request, true, T.Audit(waiter), T.Now).Error);
        Assert.Equal(200m, tab.Total);

        Assert.True(tab.DecideVoid(request, true, T.Audit(), T.Now).IsSuccess);

        var reversal = tab.Lines.Single(l => l.IsReversal);
        Assert.Equal(line.Id, reversal.ReversesLineId);
        Assert.Equal(-2, reversal.Quantity);
        Assert.Equal(0m, tab.Total);
        Assert.Equal(FbErrors.LineNotVoidable, tab.RequestVoid(Guid.NewGuid(), line.Id, "Yine", T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.LineNotVoidable, tab.RequestVoid(Guid.NewGuid(), reversal.Id, "Ters kalem", T.Audit(), T.Now).Error);
        Assert.Equal(FourEyesDecision.AlreadyDecided, tab.DecideVoid(request, false, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void KK5_rejected_void_adds_nothing_and_allows_a_new_request()
    {
        var tab = OpenTab();
        var line = tab.AddLine(Guid.NewGuid(), Item(), 1, T.Audit(), T.Now).Value;
        var request = Guid.NewGuid();
        tab.RequestVoid(request, line.Id, "Hata", T.Audit(), T.Now);

        tab.DecideVoid(request, false, T.Audit(), T.Now);

        Assert.DoesNotContain(tab.Lines, l => l.IsReversal);
        Assert.True(tab.RequestVoid(Guid.NewGuid(), line.Id, "Yeniden", T.Audit(), T.Now).IsSuccess);
        Assert.Equal(FbErrors.NoteRequired, tab.RequestVoid(Guid.NewGuid(), line.Id, " ", T.Audit(), T.Now).Error);
    }

    [Fact]
    public void KK6_place_assignment_is_audited_with_old_and_new_value()
    {
        var tab = OpenTab();

        tab.AssignPlace("Slot 12-03", T.Audit(), T.Now);

        Assert.Equal("Slot 12-03", tab.Place);
        Assert.Contains(tab.PendingChanges, c => c.Kind == "PlaceAssigned" && c.Detail == "Masa 4 -> Slot 12-03");
        Assert.Equal(FbErrors.PlaceRequired, tab.AssignPlace(" ", T.Audit(), T.Now).Error);
    }

    [Fact]
    public void KK7_close_requires_payments_equal_to_total_and_valid_methods()
    {
        var tab = OpenTab();
        tab.AddLine(Guid.NewGuid(), Item(100m), 3, T.Audit(), T.Now);
        var player = Guid.NewGuid();

        Assert.Equal(FbErrors.PaymentMismatch, tab.Close([new PaymentInput(Guid.NewGuid(), PaymentMethod.Cash, 299.99m, null, null)], T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidPayment, tab.Close([new PaymentInput(Guid.NewGuid(), PaymentMethod.Comp, 300m, null, null)], T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidPayment, tab.Close([new PaymentInput(Guid.NewGuid(), PaymentMethod.RoomCharge, 300m, null, " ")], T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidPayment, tab.Close([new PaymentInput(Guid.NewGuid(), PaymentMethod.Cash, 0m, null, null)], T.Audit(), T.Now).Error);
        foreach (var bad in new[] { "Oda <b>", new string('1', 21), "-205", "Oda\n205" })
        {
            Assert.Equal(FbErrors.InvalidPayment, tab.Close([new PaymentInput(Guid.NewGuid(), PaymentMethod.RoomCharge, 300m, null, bad)], T.Audit(), T.Now).Error);
        }
        Assert.True(tab.IsOpen);

        var ok = tab.Close(
            [new PaymentInput(Guid.NewGuid(), PaymentMethod.Cash, 100m, null, null), new PaymentInput(Guid.NewGuid(), PaymentMethod.Comp, 100m, player, null),
             new PaymentInput(Guid.NewGuid(), PaymentMethod.RoomCharge, 100m, null, "Oda 205")], T.Audit(), T.Now);

        Assert.True(ok.IsSuccess);
        Assert.Equal(300m, tab.Payments.Sum(p => p.Amount.Amount));
        Assert.Equal(FbErrors.TabClosed, tab.Close([], T.Audit(), T.Now).Error);
    }

    [Fact]
    public void KK7_pending_void_blocks_close_and_fully_voided_tab_closes_with_no_payments()
    {
        var tab = OpenTab();
        var line = tab.AddLine(Guid.NewGuid(), Item(), 1, T.Audit(), T.Now).Value;
        var request = Guid.NewGuid();
        tab.RequestVoid(request, line.Id, "Hata", T.Audit(), T.Now);

        Assert.Equal(FbErrors.VoidPending, tab.Close([], T.Audit(), T.Now).Error);

        tab.DecideVoid(request, true, T.Audit(), T.Now);
        Assert.True(tab.Close([], T.Audit(), T.Now).IsSuccess);
    }

    [Fact]
    public void Stock_balance_equals_sum_of_movements_and_only_sales_may_go_negative()
    {
        var item = StockItem.Define(Guid.NewGuid(), T.Tenant, "Köfte", "kg", T.Audit(), T.Now).Value;

        Assert.True(item.Receive(Guid.NewGuid(), 10m, "Mal kabul", T.Audit(), T.Now).IsSuccess);
        Assert.True(item.Waste(Guid.NewGuid(), 1.5m, "Bozuldu", T.Audit(), T.Now).IsSuccess);
        Assert.Equal(FbErrors.InsufficientStock, item.Waste(Guid.NewGuid(), 9m, "Fazla", T.Audit(), T.Now).Error);
        Assert.True(item.Consume(Guid.NewGuid(), Guid.NewGuid(), 20m, T.Audit(), T.Now).IsSuccess);
        Assert.True(item.Count(Guid.NewGuid(), 5m, T.Audit(), T.Now).IsSuccess);

        Assert.Equal(5m, item.Balance);
        Assert.Equal(item.Balance, item.PendingMovements.Sum(m => m.Quantity));
        Assert.Equal(StockMovementKind.CountAdjustment, item.PendingMovements[^1].Kind);
    }

    [Fact]
    public void Stock_rules_quantity_note_and_zero_count_difference()
    {
        var item = StockItem.Define(Guid.NewGuid(), T.Tenant, "Süt", "lt", T.Audit(), T.Now).Value;
        item.Receive(Guid.NewGuid(), 5m, "", T.Audit(), T.Now);

        Assert.Equal(FbErrors.InvalidStockQuantity, item.Receive(Guid.NewGuid(), 0m, "", T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidStockQuantity, item.Receive(Guid.NewGuid(), 1.0001m, "", T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidStockQuantity, item.Receive(Guid.NewGuid(), -1m, "", T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.NoteRequired, item.Waste(Guid.NewGuid(), 1m, " ", T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidStockQuantity, item.Count(Guid.NewGuid(), -1m, T.Audit(), T.Now).Error);

        var before = item.PendingMovements.Count;
        item.Count(Guid.NewGuid(), 5m, T.Audit(), T.Now);
        Assert.Equal(before, item.PendingMovements.Count);
    }

    [Fact]
    public void Recipe_needs_distinct_positive_lines()
    {
        var a = Guid.NewGuid();

        Assert.Equal(FbErrors.InvalidRecipe, Recipe.Define(T.Tenant, Guid.NewGuid(), [], T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidRecipe, Recipe.Define(T.Tenant, Guid.NewGuid(), [new RecipeLine(a, 1m), new RecipeLine(a, 2m)], T.Audit(), T.Now).Error);
        Assert.Equal(FbErrors.InvalidRecipe, Recipe.Define(T.Tenant, Guid.NewGuid(), [new RecipeLine(a, 0m)], T.Audit(), T.Now).Error);
        Assert.True(Recipe.Define(T.Tenant, Guid.NewGuid(), [new RecipeLine(a, 0.150m)], T.Audit(), T.Now).IsSuccess);
    }

    [Fact]
    public void Outlet_kinds_are_casino_bar_and_restaurant_only()
    {
        Assert.Equal(["CasinoBar", "Restaurant"], Enum.GetNames<OutletKind>());
        Assert.Equal(FbErrors.NameRequired, Outlet.Define(Guid.NewGuid(), T.Tenant, " ", "Bar", OutletKind.CasinoBar, T.Audit(), T.Now).Error);
    }
}
