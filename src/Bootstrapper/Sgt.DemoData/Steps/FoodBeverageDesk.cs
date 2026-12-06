using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Application.Menu;
using Sgt.Modules.FoodBeverage.Application.Tabs;

namespace Sgt.DemoData.Steps;

/// <summary>F&amp;B satış yeri, menü ve adisyonlar (S Plus). Oda hesabı adisyonu otel adımından çağrılır.</summary>
public sealed class FoodBeverageDesk(DemoCommands commands)
{
    private const decimal Tax = 10m;

    private static readonly (string Name, string Category, decimal Price)[] Items =
    [
        ("Türk kahvesi", "İçecek", 90m), ("Kola", "İçecek", 80m), ("Kokteyl", "İçecek", 260m), ("Viski (çift)", "İçecek", 320m),
        ("Club sandviç", "Yemek", 240m), ("Izgara köfte", "Yemek", 380m), ("Balık tabağı", "Yemek", 520m), ("Cheesecake", "Tatlı", 160m),
    ];

    private readonly List<Guid> _menu = [];
    private Guid _bar;
    private Guid _restaurant;

    public async Task Define(DemoRun run, CancellationToken ct)
    {
        _bar = run.NextGuid();
        _restaurant = run.NextGuid();
        var audit = run.Audit(DemoUsers.CasinoManager.Id);
        await commands.Ask<ICommandHandler<DefineOutletCommand, Guid>, Guid>("F&B yeri", h => h.Handle(new DefineOutletCommand(run.Tenant, _bar, "BAR-1", "Casino Bar", "CasinoBar", audit), ct));
        await commands.Ask<ICommandHandler<DefineOutletCommand, Guid>, Guid>("F&B yeri", h => h.Handle(new DefineOutletCommand(run.Tenant, _restaurant, "RST-1", "Restoran", "Restaurant", run.Audit(DemoUsers.CasinoManager.Id)), ct));
        foreach (var (name, category, price) in Items)
        {
            var id = await commands.Ask<ICommandHandler<DefineMenuItemCommand, Guid>, Guid>(
                "menü kalemi", h => h.Handle(new DefineMenuItemCommand(run.Tenant, run.NextGuid(), name, category, "TRY", price, Tax, run.Audit(DemoUsers.CasinoManager.Id)), ct));
            _menu.Add(id);
        }
    }

    /// <summary>Adisyon açar, kalem ekler ve verilen ödeme türüyle kapatır; kapanan toplamı döner.</summary>
    public async Task<decimal> Sell(DemoRun run, string place, Guid? player, string method, string? roomReference, bool restaurant, CancellationToken ct)
    {
        var tab = run.NextGuid();
        var outlet = restaurant ? _restaurant : _bar;
        await commands.Ask<ICommandHandler<OpenTabCommand, Guid>, Guid>(
            "adisyon", h => h.Handle(new OpenTabCommand(run.Tenant, tab, outlet, place, "TRY", player, run.Audit(DemoUsers.Cashier.Id)), ct));
        var lines = run.Next(2, 5);
        for (var i = 0; i < lines; i++)
        {
            var item = run.Pick(_menu);
            var qty = run.Next(1, 4);
            await commands.Ask<ICommandHandler<AddTabLineCommand, Guid>, Guid>(
                "adisyon kalemi", h => h.Handle(new AddTabLineCommand(run.Tenant, tab, run.NextGuid(), item, qty, run.Audit(DemoUsers.Cashier.Id)), ct));
        }

        var view = await commands.Query<GetTabQuery, TabView?>(new GetTabQuery(run.Tenant, tab), ct) ?? throw new DemoSeedException("Adisyon okunamadı.");
        var payment = new PaymentLine(run.NextGuid(), method, view.Total, method == "Comp" ? player : null, roomReference);
        await commands.Do<ICommandHandler<CloseTabCommand>>("adisyon kapama", h => h.Handle(new CloseTabCommand(run.Tenant, tab, [payment], run.Audit(DemoUsers.Cashier.Id)), ct));
        run.Clock.Advance(TimeSpan.FromMinutes(7));
        return view.Total;
    }
}
