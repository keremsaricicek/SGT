using Sgt.BuildingBlocks;
using Sgt.DemoData;
using Sgt.Modules.Audit.Application.Incidents;
using Sgt.Modules.Finance.Application.TableOps;
using Sgt.Modules.Hotel.Application.Billing;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Loyalty.Application.Promotions;
using Sgt.Modules.Loyalty.Application.Tournaments;
using Sgt.Modules.Notifications.Application.Feed;
using Sgt.Modules.Slot.Application.Handpays;
using Sgt.Modules.Slot.Application.Progressive;
using Sgt.Modules.Slot.Application.Sessions;
using Sgt.Modules.Slot.Application.Tito;

namespace Sgt.Api.Tests.DemoData;

/// <summary>Vitrin adımları (masa fill/drop, el ödemesi, TITO, progressive, kupon, turnuva, otel, gözetim, bildirim) demo verisinde görünür.</summary>
[Collection(DemoSeedGroup.Name)]
public sealed class DemoShowcaseTests(DemoSeedFixture fx)
{
    private static readonly TenantId Tenant = ApiFactory.Tenant;

    [Fact]
    public async Task Table_fill_is_in_stock_and_drop_is_counted()
    {
        var stock = await fx.Query<GetTableStockQuery, TableStockResult>(new GetTableStockQuery(Tenant));
        var drops = await fx.Query<ListTableOperationsQuery, TableOperationPage>(new ListTableOperationsQuery(Tenant, TableOpsFamily.Drops, null, null, null, 50));

        Assert.Contains(stock.Lines, l => l.Amount >= 25_000m);
        Assert.NotEmpty(drops.Items);
    }

    [Fact]
    public async Task Slot_handpay_session_tito_and_progressive_exist()
    {
        Assert.True((await fx.Query<ListHandpaysQuery, IReadOnlyList<HandpayView>>(new ListHandpaysQuery(Tenant, null))).Count >= 2);
        Assert.NotEmpty(await fx.Query<ListSessionsQuery, IReadOnlyList<SlotSessionView>>(new ListSessionsQuery(Tenant, true, null)));
        Assert.True((await fx.Query<ListTitoQuery, IReadOnlyList<TitoView>>(new ListTitoQuery(Tenant, null))).Count >= 2);
        var progressives = await fx.Query<ListProgressivesQuery, IReadOnlyList<ProgressiveView>>(new ListProgressivesQuery(Tenant));
        Assert.Contains(progressives, p => p.Code == "PROG-MAJOR");
        Assert.Contains(progressives, p => p.Code == "PROG-MINI");
    }

    [Fact]
    public async Task Promotion_coupon_and_tournament_exist()
    {
        Assert.Contains(await fx.Query<ListPromotionsQuery, IReadOnlyList<PromotionView>>(new ListPromotionsQuery(Tenant)), p => p.Code == "HOSGELDIN" && p.IssuedCount == 2);
        Assert.Contains(await fx.Query<ListTournamentsQuery, IReadOnlyList<TournamentView>>(new ListTournamentsQuery(Tenant, null)), t => t.Registered == 4 && t.Status == "Running");
    }

    [Fact]
    public async Task Hotel_invoice_group_block_and_housekeeping_tasks_exist()
    {
        Assert.Single((await fx.Query<ListInvoicesQuery, InvoicePage>(new ListInvoicesQuery(Tenant, null, null, null, 50))).Items, i => i.Kind == "Invoice"); // ikinci kapanmış folio faturasız kalır
        Assert.Contains(await fx.Query<ListGroupBlocksQuery, IReadOnlyList<GroupBlockView>>(new ListGroupBlocksQuery(Tenant)), b => b.Code == "GRP-DEMO");
        Assert.True((await fx.Query<ListTasksQuery, HousekeepingTaskPage>(new ListTasksQuery(Tenant, null, null, null, null, null, 50))).Items.Count >= 2);
    }

    [Fact]
    public async Task Surveillance_incident_and_manager_notifications_exist()
    {
        var incidents = await fx.Query<ListIncidentsQuery, Result<IncidentPage>>(new ListIncidentsQuery(Tenant, null, null, null, null, null, 50));
        Assert.NotEmpty(incidents.Value.Items);

        var feed = await fx.Query<ListNotificationsQuery, NotificationPage>(new ListNotificationsQuery(Tenant, DemoUsers.CasinoManager.Id, false, null, null, 50));
        Assert.NotEmpty(feed.Items);
    }
}
