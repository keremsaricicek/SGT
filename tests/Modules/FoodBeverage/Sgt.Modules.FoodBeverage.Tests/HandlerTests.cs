using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Application.Menu;
using Sgt.Modules.FoodBeverage.Application.Stock;
using Sgt.Modules.FoodBeverage.Application.Tabs;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Tests;

/// <summary>Spec 031–033 uygulama dilimleri; bellek içi sahtelerle.</summary>
public sealed class HandlerTests
{
    private readonly FakeOutlets _outlets = new();
    private readonly FakeMenu _menu = new();
    private readonly FakeTabs _tabs = new();
    private readonly FakeStock _stock = new();
    private readonly FakePlayers _players = new();
    private readonly FakeComps _comps = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    private Guid? _outletId;

    private async Task<Guid> Outlet()
    {
        if (_outletId is { } known)
        {
            return known;
        }

        var id = Guid.NewGuid();
        var r = await new DefineOutletHandler(_outlets, _clock, _uow).Handle(new DefineOutletCommand(T.Tenant, id, "BAR1", "Casino Bar", "CasinoBar", T.Audit()), default);
        Assert.True(r.IsSuccess);
        _outletId = id;
        return id;
    }

    private async Task<Guid> Item(decimal price = 100m, string currency = "TRY")
    {
        var id = Guid.NewGuid();
        var r = await new DefineMenuItemHandler(_menu, _clock, _uow).Handle(new DefineMenuItemCommand(T.Tenant, id, "Burger", "Yemek", currency, price, 0m, T.Audit()), default);
        Assert.True(r.IsSuccess);
        return id;
    }

    private async Task<Guid> Tab(Guid? player = null, string currency = "TRY")
    {
        var id = Guid.NewGuid();
        var r = await new OpenTabHandler(_tabs, _outlets, _players, _clock, _uow).Handle(new OpenTabCommand(T.Tenant, id, await Outlet(), "Masa 4", currency, player, T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : "");
        return id;
    }

    private Task<Result<Guid>> Add(Guid tab, Guid item, int qty = 1, Guid? lineId = null, UserId? actor = null) =>
        new AddTabLineHandler(_tabs, _menu, _clock, _uow).Handle(new AddTabLineCommand(T.Tenant, tab, lineId ?? Guid.NewGuid(), item, qty, T.Audit(actor)), default);

    private CloseTabHandler Close() => new(_tabs, new CompPaymentGuard(_players, _comps, _tabs), new StockConsumer(_stock), _clock, _uow);

    private Task<Result> CloseWith(Guid tab, params PaymentLine[] payments) =>
        Close().Handle(new CloseTabCommand(T.Tenant, tab, payments, T.Audit()), default);

    private static PaymentLine Cash(decimal amount) => new(Guid.NewGuid(), "Cash", amount, null, null);

    [Fact]
    public async Task KK3_open_is_idempotent_by_tab_id_and_mismatch_is_refused()
    {
        var outlet = await Outlet();
        var id = Guid.NewGuid();
        var handler = new OpenTabHandler(_tabs, _outlets, _players, _clock, _uow);

        var first = await handler.Handle(new OpenTabCommand(T.Tenant, id, outlet, "Masa 4", "TRY", null, T.Audit()), default);
        var same = await handler.Handle(new OpenTabCommand(T.Tenant, id, outlet, "Masa 4", "TRY", null, T.Audit()), default);
        var other = await handler.Handle(new OpenTabCommand(T.Tenant, id, outlet, "Masa 9", "TRY", null, T.Audit()), default);
        var noOutlet = await handler.Handle(new OpenTabCommand(T.Tenant, Guid.NewGuid(), Guid.NewGuid(), "Masa 1", "TRY", null, T.Audit()), default);

        Assert.Equal(id, same.Value);
        Assert.True(first.IsSuccess);
        Assert.Equal(FbErrors.DuplicateRequestMismatch, other.Error);
        Assert.Equal(FbErrors.OutletNotFound, noOutlet.Error);
        Assert.Single(_tabs.Items);
    }

    [Fact]
    public async Task KK1_outlet_codes_are_unique_and_kind_is_validated()
    {
        await Outlet();
        var handler = new DefineOutletHandler(_outlets, _clock, _uow);

        var dup = await handler.Handle(new DefineOutletCommand(T.Tenant, Guid.NewGuid(), "bar1", "Başka", "Restaurant", T.Audit()), default);
        var kind = await handler.Handle(new DefineOutletCommand(T.Tenant, Guid.NewGuid(), "ODA", "Oda servisi", "RoomService", T.Audit()), default);

        Assert.Equal(FbErrors.CodeTaken, dup.Error);
        Assert.Equal(FbErrors.InvalidOutletKind, kind.Error);
    }

    [Fact]
    public async Task KK4_add_line_is_idempotent_by_line_id()
    {
        var tab = await Tab();
        var item = await Item();
        var lineId = Guid.NewGuid();

        var first = await Add(tab, item, 2, lineId);
        var again = await Add(tab, item, 2, lineId);
        var mismatch = await Add(tab, item, 3, lineId);

        Assert.Equal(lineId, again.Value);
        Assert.True(first.IsSuccess);
        Assert.Equal(FbErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.Single(_tabs.Items[tab].Lines);
        Assert.Equal(FbErrors.ItemNotFound, (await Add(tab, Guid.NewGuid())).Error);
    }

    [Fact]
    public async Task KK5_void_flow_needs_second_person()
    {
        var tab = await Tab();
        var item = await Item(100m);
        var waiter = UserId.New();
        var line = (await Add(tab, item, 2, actor: waiter)).Value;
        var request = Guid.NewGuid();

        var ask = await new RequestLineVoidHandler(_tabs, _clock, _uow).Handle(new RequestLineVoidCommand(T.Tenant, tab, request, line, "Yanlış", T.Audit(waiter)), default);
        var askAgain = await new RequestLineVoidHandler(_tabs, _clock, _uow).Handle(new RequestLineVoidCommand(T.Tenant, tab, request, line, "Yanlış", T.Audit(waiter)), default);
        var self = await new DecideLineVoidHandler(_tabs, _clock, _uow).Handle(new DecideLineVoidCommand(T.Tenant, tab, request, true, T.Audit(waiter)), default);
        var ok = await new DecideLineVoidHandler(_tabs, _clock, _uow).Handle(new DecideLineVoidCommand(T.Tenant, tab, request, true, T.Audit()), default);

        Assert.True(ask.IsSuccess);
        Assert.True(askAgain.IsSuccess);
        Assert.Equal(FourEyesDecision.SameUser, self.Error);
        Assert.True(ok.IsSuccess);
        Assert.Equal(0m, _tabs.Items[tab].Total);
    }

    [Fact]
    public async Task KK7_close_is_idempotent_with_same_payments_and_refuses_different_ones()
    {
        var tab = await Tab();
        await Add(tab, await Item(100m));
        var pay = Cash(100m);

        var first = await CloseWith(tab, pay);
        var again = await CloseWith(tab, pay);
        var different = await CloseWith(tab, Cash(100m));

        Assert.True(first.IsSuccess);
        Assert.True(again.IsSuccess);
        Assert.Equal(FbErrors.TabAlreadyClosed, different.Error);
    }

    [Fact]
    public async Task Spec033_comp_payment_checks_player_restriction_and_remaining_food_comp()
    {
        var player = Guid.NewGuid();
        _comps.Granted[(player, "TRY")] = 150m;
        var item = await Item(100m);

        var first = await Tab();
        await Add(first, item);
        var paid = await CloseWith(first, new PaymentLine(Guid.NewGuid(), "Comp", 100m, player, null));

        var second = await Tab();
        await Add(second, item);
        var over = await CloseWith(second, new PaymentLine(Guid.NewGuid(), "Comp", 100m, player, null));
        _players.Restricted.Add(player);
        var restricted = await CloseWith(second, new PaymentLine(Guid.NewGuid(), "Comp", 50m, player, null), Cash(50m));
        _players.Missing.Add(player);
        var missing = await CloseWith(second, new PaymentLine(Guid.NewGuid(), "Comp", 50m, player, null), Cash(50m));

        Assert.True(paid.IsSuccess);
        Assert.Equal(FbErrors.CompInsufficient, over.Error);
        Assert.Equal(FbErrors.PlayerRestricted, restricted.Error);
        Assert.Equal(FbErrors.PlayerNotFound, missing.Error);
        Assert.True(_tabs.Items[second].IsOpen);
        Assert.Contains(player, _tabs.Locked);
    }

    [Fact]
    public async Task Spec033_comp_does_not_cross_currencies()
    {
        var player = Guid.NewGuid();
        _comps.Granted[(player, "TRY")] = 1_000m;
        var tab = await Tab(currency: "EUR");
        await Add(tab, await Item(10m, "EUR"));

        var result = await CloseWith(tab, new PaymentLine(Guid.NewGuid(), "Comp", 10m, player, null));

        Assert.Equal(FbErrors.CompInsufficient, result.Error);
    }

    [Fact]
    public async Task Spec032_close_consumes_net_recipe_quantities_once()
    {
        var item = await Item(100m);
        var meat = Guid.NewGuid();
        var define = new DefineStockItemHandler(_stock, _clock, _uow);
        await define.Handle(new DefineStockItemCommand(T.Tenant, meat, "Köfte", "kg", T.Audit()), default);
        await new ReceiveStockHandler(_stock, _clock, _uow).Handle(new ReceiveStockCommand(T.Tenant, Guid.NewGuid(), meat, 10m, "Kabul", T.Audit()), default);
        await new DefineRecipeHandler(_menu, _stock, _clock, _uow).Handle(new DefineRecipeCommand(T.Tenant, item, [new RecipeLineInput(meat, 0.150m)], T.Audit()), default);
        var plain = await Item(20m);
        var tab = await Tab();
        var burger = (await Add(tab, item, 3)).Value;
        await Add(tab, plain, 2);
        var request = Guid.NewGuid();
        await new RequestLineVoidHandler(_tabs, _clock, _uow).Handle(new RequestLineVoidCommand(T.Tenant, tab, request, burger, "Fazla", T.Audit()), default);
        await new DecideLineVoidHandler(_tabs, _clock, _uow).Handle(new DecideLineVoidCommand(T.Tenant, tab, request, true, T.Audit()), default);
        await Add(tab, item, 2);
        var pay = Cash(240m);

        await CloseWith(tab, pay);
        await CloseWith(tab, pay);

        Assert.Equal(10m - 0.300m, _stock.Items[meat].Balance);
        var sales = _stock.Items[meat].PendingMovements.Where(m => m.Kind == StockMovementKind.Sale).ToList();
        Assert.Single(sales);
        Assert.Equal(tab, sales[0].SourceId);
    }

    [Fact]
    public async Task Spec032_stock_commands_are_idempotent_and_count_writes_difference()
    {
        var id = Guid.NewGuid();
        await new DefineStockItemHandler(_stock, _clock, _uow).Handle(new DefineStockItemCommand(T.Tenant, id, "Süt", "lt", T.Audit()), default);
        var receive = new ReceiveStockHandler(_stock, _clock, _uow);
        var movement = Guid.NewGuid();

        await receive.Handle(new ReceiveStockCommand(T.Tenant, movement, id, 5m, "Kabul", T.Audit()), default);
        var again = await receive.Handle(new ReceiveStockCommand(T.Tenant, movement, id, 5m, "Kabul", T.Audit()), default);
        var mismatch = await receive.Handle(new ReceiveStockCommand(T.Tenant, movement, id, 6m, "Kabul", T.Audit()), default);
        var count = await new CountStockHandler(_stock, _clock, _uow).Handle(new CountStockCommand(T.Tenant, Guid.NewGuid(), id, 4.5m, T.Audit()), default);
        var waste = await new WasteStockHandler(_stock, _clock, _uow).Handle(new WasteStockCommand(T.Tenant, Guid.NewGuid(), id, 10m, "Döküldü", T.Audit()), default);
        var missing = await receive.Handle(new ReceiveStockCommand(T.Tenant, Guid.NewGuid(), Guid.NewGuid(), 1m, "", T.Audit()), default);

        Assert.True(again.IsSuccess);
        Assert.Equal(FbErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.True(count.IsSuccess);
        Assert.Equal(FbErrors.InsufficientStock, waste.Error);
        Assert.Equal(FbErrors.StockItemNotFound, missing.Error);
        Assert.Equal(4.5m, _stock.Items[id].Balance);
        Assert.Equal(2, _stock.Items[id].PendingMovements.Count);
    }

    [Fact]
    public async Task Menu_price_change_and_activation()
    {
        var item = await Item(100m);

        var changed = await new ChangeMenuItemPriceHandler(_menu, _clock, _uow).Handle(new ChangeMenuItemPriceCommand(T.Tenant, item, "TRY", 120m, 10m, T.Audit()), default);
        var off = await new SetMenuItemActiveHandler(_menu, _clock, _uow).Handle(new SetMenuItemActiveCommand(T.Tenant, item, false, T.Audit()), default);
        var tab = await Tab();

        Assert.True(changed.IsSuccess);
        Assert.True(off.IsSuccess);
        Assert.Equal(120m, _menu.Items[item].Price.Amount);
        Assert.Equal(FbErrors.ItemInactive, (await Add(tab, item)).Error);
        Assert.Equal(FbErrors.ItemNotFound, (await new SetMenuItemActiveHandler(_menu, _clock, _uow).Handle(new SetMenuItemActiveCommand(T.Tenant, Guid.NewGuid(), true, T.Audit()), default)).Error);
    }

    [Fact]
    public async Task Tab_list_is_paged_with_cursor()
    {
        for (var i = 0; i < 3; i++)
        {
            await Tab();
        }

        var page = await new ListTabsHandler(_tabs).Handle(new ListTabsQuery(T.Tenant, null, null, null, null, 2), default);

        Assert.Equal(2, page.Items.Count);
        Assert.NotNull(page.NextBeforeId);
    }
}
