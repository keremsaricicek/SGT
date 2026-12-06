using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Application.Menu;
using Sgt.Modules.FoodBeverage.Application.Stock;
using Sgt.Modules.FoodBeverage.Application.Tabs;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Tests;

/// <summary>Spec 053 KK2: kapalı adisyon ödemesi dört gözlü ters kayıtla düzeltilir; adisyon değişmez.</summary>
public sealed class PaymentCorrectionTests
{
    private readonly FakeOutlets _outlets = new();
    private readonly FakeMenu _menu = new();
    private readonly FakeTabs _tabs = new();
    private readonly FakeStock _stock = new();
    private readonly FakePlayers _players = new();
    private readonly FakeComps _comps = new();
    private readonly FakeCorrections _corrections = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    private async Task<(Guid Tab, Guid Payment)> ClosedTab(string method = "Comp", Guid? player = null)
    {
        var outlet = Guid.NewGuid();
        await new DefineOutletHandler(_outlets, _clock, _uow).Handle(new DefineOutletCommand(T.Tenant, outlet, "B" + outlet.ToString("N")[..6], "Bar", "CasinoBar", T.Audit()), default);
        var item = Guid.NewGuid();
        await new DefineMenuItemHandler(_menu, _clock, _uow).Handle(new DefineMenuItemCommand(T.Tenant, item, "Burger", "Yemek", "TRY", 100m, 0m, T.Audit()), default);
        var tab = Guid.NewGuid();
        await new OpenTabHandler(_tabs, _outlets, _players, _clock, _uow).Handle(new OpenTabCommand(T.Tenant, tab, outlet, "Masa", "TRY", null, T.Audit()), default);
        await new AddTabLineHandler(_tabs, _menu, _clock, _uow).Handle(new AddTabLineCommand(T.Tenant, tab, Guid.NewGuid(), item, 1, T.Audit()), default);
        var payment = Guid.NewGuid();
        var p = player ?? Guid.NewGuid();
        _comps.Granted[(p, "TRY")] = 500m;
        var closed = await new CloseTabHandler(_tabs, new CompPaymentGuard(_players, _comps, _tabs), new StockConsumer(_stock), _clock, _uow)
            .Handle(new CloseTabCommand(T.Tenant, tab, [new PaymentLine(payment, method, 100m, method == "Comp" ? p : null, null)], T.Audit()), default);
        Assert.True(closed.IsSuccess, closed.IsFailure ? closed.Error.Code : "");
        return (tab, payment);
    }

    private Task<Result<Guid>> Request(Guid tab, Guid payment, Guid? requestId = null, UserId? actor = null, string note = "Yanlış comp") =>
        new RequestPaymentCorrectionHandler(_tabs, _corrections, _clock, _uow)
            .Handle(new RequestPaymentCorrectionCommand(T.Tenant, tab, payment, requestId ?? Guid.NewGuid(), note, T.Audit(actor)), default);

    private Task<Result> Decide(Guid tab, Guid request, bool approve, UserId? actor = null) =>
        new DecidePaymentCorrectionHandler(_corrections, _clock, _uow).Handle(new DecidePaymentCorrectionCommand(T.Tenant, tab, request, approve, T.Audit(actor)), default);

    [Fact]
    public async Task Open_tab_cash_payment_and_blank_note_are_refused()
    {
        var (tab, payment) = await ClosedTab();
        var (cashTab, cashPayment) = await ClosedTab("Cash");

        Assert.Equal(FbErrors.NoteRequired, (await Request(tab, payment, note: " ")).Error);
        Assert.Equal(FbErrors.PaymentNotFound, (await Request(tab, Guid.NewGuid())).Error);
        Assert.Equal(FbErrors.PaymentNotCorrectable, (await Request(cashTab, cashPayment)).Error);
    }

    [Fact]
    public async Task Request_is_idempotent_and_one_active_per_payment()
    {
        var (tab, payment) = await ClosedTab();
        var id = Guid.NewGuid();

        var first = await Request(tab, payment, id);
        var again = await Request(tab, payment, id);
        var second = await Request(tab, payment);

        Assert.Equal(id, first.Value);
        Assert.Equal(id, again.Value);
        Assert.Equal(FbErrors.CorrectionExists, second.Error);
        Assert.Single(_corrections.Items);
    }

    [Fact]
    public async Task Requester_cannot_decide_but_another_user_can_once()
    {
        var (tab, payment) = await ClosedTab();
        var requester = UserId.New();
        var id = (await Request(tab, payment, actor: requester)).Value;

        var self = await Decide(tab, id, true, requester);
        var ok = await Decide(tab, id, true);
        var twice = await Decide(tab, id, false);

        Assert.True(self.IsFailure);
        Assert.True(ok.IsSuccess);
        Assert.True(twice.IsFailure);
        Assert.Equal(DecisionStatus.Approved, _corrections.Items[id].Decision.Status);
    }

    [Fact]
    public async Task Rejected_request_allows_a_new_one_and_wrong_tab_is_not_found()
    {
        var (tab, payment) = await ClosedTab();
        var id = (await Request(tab, payment)).Value;

        var wrongTab = await Decide(Guid.NewGuid(), id, true);
        await Decide(tab, id, false);
        var retry = await Request(tab, payment);

        Assert.Equal(FbErrors.CorrectionNotFound, wrongTab.Error);
        Assert.True(retry.IsSuccess);
    }
}
