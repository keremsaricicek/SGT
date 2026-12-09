using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Contracts;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Api.Tests;

/// <summary>
/// Rapor kaynağı sorguları gerçek PostgreSQL'de: tenant yalıtımı, aralık sınırı (yarı açık), SQL'de toplama, iş günü saat dilimi.
/// Tohum veri ham SQL'dir (kısıt/tetikleyici atlanır: session_replication_role = replica); her test kendi kiracısını kullanır.
/// </summary>
public sealed class ReportSourceQueryTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    // KKTC kış saati UTC+2: 10 Kasım yerel günü = [09 Kasım 22:00Z, 10 Kasım 22:00Z).
    private static readonly DateTimeOffset From = new(2026, 11, 9, 22, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 11, 11, 22, 0, 0, TimeSpan.Zero); // 10 ve 11 Kasım

    private static string Q(string s) => $"'{s}'";

    private static string At(int day, int hour, int minute = 0) => Q($"2026-11-{day:00}T{hour:00}:{minute:00}:00Z");

    [Fact]
    public async Task Player_play_totals_group_by_player_currency_with_local_days_wager_and_tenant_scope()
    {
        var tenant = Guid.NewGuid();
        var (a, b, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        string Rating(Guid t, Guid player, string currency, string? start, string? finish, decimal avg, decimal theo, decimal result) =>
            $"INSERT INTO gaming_floor.ratings (id, tenant_id, player_id, table_id, table_code, currency, house_edge_percent, hands_per_hour, started_at, started_by, finished_at, average_bet, theoretical_win, player_result) " +
            $"VALUES (gen_random_uuid(), '{t}', '{player}', gen_random_uuid(), 'BJ-1', '{currency}', 1.5, 60, {start}, gen_random_uuid(), {finish ?? "NULL"}, {avg}, {theo}, {result});";
        await Seed(
            Rating(tenant, a, "EUR", At(10, 16, 30), At(10, 18, 30), 100m, 120m, -50m),   // 2 saat × 60 el × 100 = 12000
            Rating(tenant, a, "EUR", At(10, 18, 30), At(10, 19, 30), 50m, 30m, 20m),     // aynı yerel gün, 1 saat = 3000
            Rating(tenant, a, "EUR", At(11, 7, 0), At(11, 8, 0), 10m, 5m, 0m),           // ikinci gün
            Rating(tenant, a, "TRY", At(10, 9, 0), At(10, 10, 0), 10m, 1m, 3m),
            Rating(tenant, a, "EUR", At(9, 21, 0), At(9, 21, 30), 10m, 99m, 99m),        // 09 Kasım 23:30 yerel: aralık dışı (önceki gün)
            Rating(tenant, a, "EUR", At(10, 9, 0), null, 10m, 98m, 98m),                  // bitmemiş
            Rating(tenant, b, "EUR", At(10, 9, 0), At(10, 10, 0), 10m, 7m, -1m),
            Rating(Guid.NewGuid(), other, "EUR", At(10, 9, 0), At(10, 10, 0), 10m, 1000m, 1000m)); // başka kiracı

        await using var scope = api.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IPlayerPlayQuery>().ForRange(new TenantId(tenant), From, To, default);

        Assert.Equal(3, rows.Count);
        var eur = rows.Single(r => r.PlayerId == a && r.Currency == "EUR");
        Assert.Equal((2, 155m, 15600m, -30m), (eur.DaysPlayed, eur.TheoreticalWin, eur.TotalWager, eur.PlayerResult));
        var tryRow = rows.Single(r => r.PlayerId == a && r.Currency == "TRY");
        Assert.Equal((1, 1m, 600m, 3m), (tryRow.DaysPlayed, tryRow.TheoreticalWin, tryRow.TotalWager, tryRow.PlayerResult));
        Assert.Equal(7m, rows.Single(r => r.PlayerId == b).TheoreticalWin);
    }

    [Fact]
    public async Task Table_hourly_groups_by_local_hour_table_and_currency()
    {
        var tenant = Guid.NewGuid();
        string Rating(string table, string finish, decimal theo, decimal result) =>
            $"INSERT INTO gaming_floor.ratings (id, tenant_id, player_id, table_id, table_code, currency, house_edge_percent, hands_per_hour, started_at, started_by, finished_at, average_bet, theoretical_win, player_result) " +
            $"VALUES (gen_random_uuid(), '{tenant}', gen_random_uuid(), gen_random_uuid(), '{table}', 'TRY', 1.5, 60, {At(10, 8)}, gen_random_uuid(), {finish}, 10, {theo}, {result});";
        await Seed(
            Rating("BJ-1", At(10, 18, 10), 10m, -20m),   // 20:10 yerel
            Rating("BJ-1", At(10, 18, 50), 5m, 5m),      // 20:50 yerel, aynı saat
            Rating("BJ-1", At(10, 19, 5), 1m, 1m),       // 21:05
            Rating("RL-1", At(10, 18, 15), 2m, 0m),
            Rating("BJ-1", At(10, 22, 30), 1m, 1m));     // 11 Kasım 00:30 yerel: gün sınırı

        await using var scope = api.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ITableHourlyQuery>().ForRange(new TenantId(tenant), From, To, default);

        var bj20 = rows.Single(r => r.TableCode == "BJ-1" && r.Hour == 20);
        Assert.Equal((new DateOnly(2026, 11, 10), 2, 15m, 15m), (bj20.Day, bj20.Ratings, bj20.TheoreticalWin, bj20.CasinoResult)); // casino sonucu = −oyuncu sonucu
        Assert.Equal(1, rows.Single(r => r.TableCode == "BJ-1" && r.Hour == 21).Ratings);
        Assert.Contains(rows, r => r.Day == new DateOnly(2026, 11, 11) && r.Hour == 0);
        Assert.Equal(1, rows.Count(r => r.TableCode == "RL-1"));
    }

    [Fact]
    public async Task Player_account_totals_count_only_approved_in_range_by_decision_time()
    {
        var tenant = Guid.NewGuid();
        var player = Guid.NewGuid();
        string Tx(string kind, decimal amount, string status, string decided) =>
            $"INSERT INTO finance.player_account_transactions (id, tenant_id, player_id, kind, instrument, currency, amount, shift_id, requested_at, requested_by, terminal, reason_code, correlation_id, second_approval_required, status, decided_by, decided_at) " +
            $"VALUES (gen_random_uuid(), '{tenant}', '{player}', '{kind}', 'Cash', 'TRY', {amount}, gen_random_uuid(), {At(10, 8)}, gen_random_uuid(), 'T', 'R', gen_random_uuid(), false, '{status}', {(status == "Pending" ? "NULL" : "gen_random_uuid()")}, {decided});";
        await Seed(
            Tx("BuyIn", 1000m, "Approved", At(10, 10)), Tx("BuyIn", 500m, "Approved", At(11, 10)), Tx("BuyIn", 7m, "Rejected", At(10, 10)), Tx("BuyIn", 8m, "Pending", "NULL"),
            Tx("MarkerIssue", 300m, "Approved", At(10, 11)), Tx("MarkerRepayment", 120m, "Approved", At(11, 11)), Tx("CashOut", 40m, "Approved", At(10, 12)),
            Tx("BuyIn", 9999m, "Approved", At(12, 23)));  // aralık dışı

        await using var scope = api.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IPlayerAccountReportQuery>().ForRange(new TenantId(tenant), From, To, default);

        var row = Assert.Single(rows);
        Assert.Equal((1500m, 300m, 120m, 40m), (row.BuyIns, row.MarkersIssued, row.MarkerRepayments, row.CashOuts));
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IPlayerAccountReportQuery>().ForRange(new TenantId(Guid.NewGuid()), From, To, default));
    }

    [Fact]
    public async Task Loyalty_report_sums_effective_comps_and_earned_points_per_player()
    {
        var tenant = Guid.NewGuid();
        var (p1, p2) = (Guid.NewGuid(), Guid.NewGuid());
        string Comp(Guid p, string status, decimal amount, string requested) =>
            $"INSERT INTO loyalty.direct_comps (id, tenant_id, player_id, kind, currency, amount, try_rate, try_amount, description, requested_at, requested_by, terminal, reason_code, correlation_id, status, decided_by, decided_at) " +
            $"VALUES (gen_random_uuid(), '{tenant}', '{p}', 'Food', 'TRY', {amount}, 1, {amount}, 'x', {requested}, gen_random_uuid(), 'T', 'R', gen_random_uuid(), '{status}'" +
            (status == "Approved" ? ", gen_random_uuid(), now());" : ", NULL, NULL);");
        string Points(Guid p, string kind, long points, string at) =>
            $"INSERT INTO loyalty.points_entries (id, tenant_id, player_id, kind, points, source_id, actor_id, terminal, reason_code, correlation_id, at) " +
            $"VALUES (gen_random_uuid(), '{tenant}', '{p}', '{kind}', {points}, gen_random_uuid(), gen_random_uuid(), 'T', 'R', gen_random_uuid(), {at});";
        await Seed(
            Comp(p1, "Granted", 100m, At(10, 10)), Comp(p1, "Approved", 50m, At(11, 10)), Comp(p1, "Pending", 999m, At(10, 10)), Comp(p1, "Granted", 777m, At(20, 10)), Comp(p2, "Granted", 5m, At(10, 10)),
            Points(p1, "Earned", 40, At(10, 10)), Points(p1, "Earned", 60, At(11, 10)), Points(p1, "Redeemed", -30, At(10, 10)), Points(p2, "Earned", 5, At(10, 10)), Points(p2, "Earned", 500, At(20, 10)));

        await using var scope = api.Services.CreateAsyncScope();
        var query = scope.ServiceProvider.GetRequiredService<IPlayerLoyaltyReportQuery>();
        var comps = await query.Comps(new TenantId(tenant), From, To, default);
        var points = await query.Points(new TenantId(tenant), From, To, default);

        Assert.Equal(150m, comps.Single(c => c.PlayerId == p1).Amount);
        Assert.Equal(5m, comps.Single(c => c.PlayerId == p2).Amount);
        Assert.Equal(100L, points.Single(c => c.PlayerId == p1).PointsEarned);
        Assert.Equal(5L, points.Single(c => c.PlayerId == p2).PointsEarned);
    }

    [Fact]
    public async Task Player_report_query_returns_host_assignments_and_numbers_for_the_tenant_only()
    {
        var tenant = Guid.NewGuid();
        var (host, p1, p2, p3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        string Player(Guid t, Guid id, string number, string? hostId) =>
            $"INSERT INTO casino_player.players (id, tenant_id, number, first_name, last_name, birth_date, birth_month, birth_day, nationality, document_type, document_cipher, document_index, host_id) " +
            $"VALUES ('{id}', '{t}', '{number}', 'A', 'B', '1990-01-01', 1, 1, 'TR', 'NationalId', 'c', '{Guid.NewGuid()}', {hostId ?? "NULL"});";
        await Seed(Player(tenant, p1, "P-1", Q(host.ToString())), Player(tenant, p2, "P-2", null), Player(Guid.NewGuid(), p3, "P-3", Q(host.ToString())));

        await using var scope = api.Services.CreateAsyncScope();
        var query = scope.ServiceProvider.GetRequiredService<IPlayerReportQuery>();
        var assignments = await query.HostAssignments(new TenantId(tenant), default);
        var numbers = await query.PlayerNumbers(new TenantId(tenant), [p1, p2, p3], default);

        Assert.Equal(new HostAssignmentDto(host, p1), Assert.Single(assignments));
        Assert.Equal(["P-1", "P-2"], numbers.Values.Order(StringComparer.Ordinal));
        Assert.False(numbers.ContainsKey(p3));
    }

    [Fact]
    public async Task Fb_report_query_sums_closed_tabs_net_of_reversals_comp_payments_and_period_end_stock()
    {
        var tenant = Guid.NewGuid();
        var (tabIn, tabOut, tabOpen) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var item = Guid.NewGuid();
        string Tab(Guid id, string status, string? closed) =>
            $"INSERT INTO fb.tabs (id, tenant_id, outlet_id, place, currency, opened_by, opened_at, status, closed_at, closed_by, touch) VALUES ('{id}', '{tenant}', gen_random_uuid(), 'M1', 'TRY', gen_random_uuid(), {At(10, 8)}, '{status}', {closed ?? "NULL"}, {(closed is null ? "NULL" : "gen_random_uuid()")}, 0);";
        string Line(Guid tab, string name, int qty, decimal price, string? reverses = null) =>
            $"INSERT INTO fb.tab_lines (id, tenant_id, tab_id, menu_item_id, name, quantity, unit_price, tax_rate_percent, reverses_line_id, added_by, at, terminal, reason_code, correlation_id) VALUES (gen_random_uuid(), '{tenant}', '{tab}', gen_random_uuid(), '{name}', {qty}, {price}, 10, {reverses ?? "NULL"}, gen_random_uuid(), {At(10, 9)}, 'T', 'R', gen_random_uuid());";
        string Pay(Guid tab, string method, decimal amount) =>
            $"INSERT INTO fb.tab_payments (id, tenant_id, tab_id, method, currency, amount, player_id) VALUES (gen_random_uuid(), '{tenant}', '{tab}', '{method}', 'TRY', {amount}, {(method == "Comp" ? "gen_random_uuid()" : "NULL")});";
        string Move(decimal qty, string at) =>
            $"INSERT INTO fb.stock_movements (id, tenant_id, stock_item_id, kind, quantity, source_id, note, actor_id, terminal, reason_code, correlation_id, at) VALUES (gen_random_uuid(), '{tenant}', '{item}', 'Receipt', {qty}, gen_random_uuid(), '', gen_random_uuid(), 'T', 'R', gen_random_uuid(), {at});";
        await Seed(
            Tab(tabIn, "Closed", At(10, 20)), Tab(tabOut, "Closed", At(15, 20)), Tab(tabOpen, "Open", null),
            Line(tabIn, "Kahve", 4, 50m), Line(tabIn, "Kahve", -1, 50m, Q(Guid.NewGuid().ToString())), Line(tabIn, "Raki", 2, 200m), Line(tabOut, "Kahve", 100, 50m), Line(tabOpen, "Kahve", 100, 50m),
            Pay(tabIn, "Comp", 120m), Pay(tabIn, "Cash", 480m), Pay(tabOut, "Comp", 9999m),
            $"INSERT INTO fb.stock_items (id, tenant_id, name, unit, balance, movement_count) VALUES ('{item}', '{tenant}', 'Süt', 'lt', 30, 2);",
            Move(10m, At(10, 9)), Move(20m, At(12, 9)));   // 12 Kasım hareketi dönem sonundan sonra: dönem sonu bakiye 10

        await using var scope = api.Services.CreateAsyncScope();
        var query = scope.ServiceProvider.GetRequiredService<IFbReportQuery>();
        var sales = await query.Sales(new TenantId(tenant), From, To, default);
        var comps = await query.Comps(new TenantId(tenant), From, To, default);
        var stock = await query.StockAt(new TenantId(tenant), To, default);

        Assert.Equal((3m, 150m), (sales.Single(s => s.Product == "Kahve").Quantity, sales.Single(s => s.Product == "Kahve").SalesAmount));
        Assert.Equal(400m, sales.Single(s => s.Product == "Raki").SalesAmount);
        Assert.Equal(120m, Assert.Single(comps).Amount);
        Assert.Equal(10m, Assert.Single(stock).Balance);
    }

    [Fact]
    public async Task Hr_report_query_groups_headcount_attendance_overtime_and_net_pay_by_current_department()
    {
        var tenant = Guid.NewGuid();
        var (e1, e2, e3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var run = Guid.NewGuid();
        string Employee(Guid id, int seq, string hire, string? terminated) =>
            $"INSERT INTO hr.employees (id, tenant_id, sequence, number, first_name, last_name, birth_date, nationality, document_type, document_blind_index, document_encrypted, status, hire_date, termination_date, terminated_recorded_at, created_at, actor_id, terminal, reason_code, correlation_id) " +
            $"VALUES ('{id}', '{tenant}', {seq}, 'E-{seq}', 'A', 'B', '1990-01-01', 'TR', 'NationalId', '{Guid.NewGuid()}', 'x', '{(terminated is null ? "Active" : "Terminated")}', '{hire}', {(terminated is null ? "NULL" : Q(terminated))}, {(terminated is null ? "NULL" : "now()")}, now(), gen_random_uuid(), 'T', 'R', gen_random_uuid());";
        string Contract(Guid e, string dept, string start) =>
            $"INSERT INTO hr.contracts (id, tenant_id, employee_id, position, department, kind, start_date, currency, monthly_gross, created_at, actor_id, terminal, reason_code, correlation_id) " +
            $"VALUES (gen_random_uuid(), '{tenant}', '{e}', 'P', '{dept}', 'Permanent', '{start}', 'TRY', 1000, now(), gen_random_uuid(), 'T', 'R', gen_random_uuid());";
        string Attend(Guid e, string direction, string at, int seq) =>
            $"INSERT INTO hr.attendance_records (id, tenant_id, employee_id, seq, direction, at, source, actor_id, terminal, reason_code, correlation_id) VALUES (gen_random_uuid(), '{tenant}', '{e}', {seq}, '{direction}', {at}, 'Card', gen_random_uuid(), 'T', 'R', gen_random_uuid());";
        string Overtime(Guid e, string status, int minutes, string date) =>
            $"INSERT INTO hr.overtime_requests (id, tenant_id, employee_id, work_date, minutes, requested_at, status, actor_id, terminal, reason_code, correlation_id) VALUES (gen_random_uuid(), '{tenant}', '{e}', '{date}', {minutes}, now(), '{status}', gen_random_uuid(), 'T', 'R', gen_random_uuid());";
        await Seed(
            Employee(e1, 1, "2020-01-01", null), Employee(e2, 2, "2020-01-01", null), Employee(e3, 3, "2020-01-01", "2026-11-01"), // e3 aralıktan önce ayrıldı
            Contract(e1, "Kasa", "2020-01-01"), Contract(e2, "Kasa", "2020-01-01"), Contract(e2, "Salon", "2026-01-01"), // e2 son sözleşme: Salon
            Attend(e1, "In", At(10, 7), 1), Attend(e1, "Out", At(10, 15), 2), Attend(e1, "In", At(10, 17), 3), Attend(e1, "In", At(11, 7), 5), Attend(e2, "In", At(10, 7), 1), Attend(e1, "In", At(20, 7), 7),
            Overtime(e1, "Approved", 90, "2026-11-10"), Overtime(e1, "Pending", 600, "2026-11-11"), Overtime(e2, "Approved", 30, "2026-11-30"),
            $"INSERT INTO hr.payroll_runs (id, tenant_id, year, month, rates_id, requested_at, status, actor_id, terminal, reason_code, correlation_id) VALUES ('{run}', '{tenant}', 2026, 11, gen_random_uuid(), now(), 'Approved', gen_random_uuid(), 'T', 'R', gen_random_uuid());",
            PayLine(tenant, run, 1, e1, 700m), PayLine(tenant, run, 2, e2, 300m));
        await Seed($"UPDATE hr.payroll_runs SET paid_at = now(), paid_by = gen_random_uuid() WHERE id = '{run}';");

        await using var scope = api.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IHrReportQuery>().ForRange(new TenantId(tenant), new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 11), default);

        // Tek kişilik bölümde kişisel maaş sızmaz (varsayılan k=5): net toplam gizlenir, kadro/devam/mesai kalır.
        var kasa = rows.Single(r => r.Department == "Kasa");
        Assert.Equal((1, 2, 90, "-", 0m), (kasa.Headcount, kasa.AttendanceDays, kasa.OvertimeMinutes, kasa.Currency, kasa.PayrollNet)); // 2 farklı yerel gün (aynı günün tekrar girişi tek sayılır)
        var salon = rows.Single(r => r.Department == "Salon");
        Assert.Equal((1, 1, 0, 0m), (salon.Headcount, salon.AttendanceDays, salon.OvertimeMinutes, salon.PayrollNet));
        Assert.DoesNotContain(rows, r => r.Department == "(Diğer)"); // birleşik grup da k'dan küçük: hiç verilmez
        Assert.DoesNotContain(rows, r => r.PayrollNet != 0m);
    }

    [Fact]
    public async Task Hr_report_merges_small_departments_and_counts_only_paid_runs()
    {
        var tenant = Guid.NewGuid();
        var (paid, unpaid) = (Guid.NewGuid(), Guid.NewGuid());
        var people = new List<(Guid Id, string Department, decimal Net)>();
        foreach (var (department, count, net) in new[] { ("Kasa", 5, 100m), ("Salon", 2, 200m), ("Bar", 3, 10m) })
        {
            people.AddRange(Enumerable.Range(0, count).Select(_ => (Guid.NewGuid(), department, net)));
        }

        var statements = new List<string>();
        var seq = 0;
        foreach (var (id, department, net) in people)
        {
            seq++;
            statements.Add(
                $"INSERT INTO hr.employees (id, tenant_id, sequence, number, first_name, last_name, birth_date, nationality, document_type, document_blind_index, document_encrypted, status, hire_date, created_at, actor_id, terminal, reason_code, correlation_id) " +
                $"VALUES ('{id}', '{tenant}', {seq}, 'E-{seq}', 'A', 'B', '1990-01-01', 'TR', 'NationalId', '{Guid.NewGuid()}', 'x', 'Active', '2020-01-01', now(), gen_random_uuid(), 'T', 'R', gen_random_uuid());");
            statements.Add(
                $"INSERT INTO hr.contracts (id, tenant_id, employee_id, position, department, kind, start_date, currency, monthly_gross, created_at, actor_id, terminal, reason_code, correlation_id) " +
                $"VALUES (gen_random_uuid(), '{tenant}', '{id}', 'P', '{department}', 'Permanent', '2020-01-01', 'TRY', 1000, now(), gen_random_uuid(), 'T', 'R', gen_random_uuid());");
            statements.Add(PayLine(tenant, paid, seq, id, net));
            statements.Add(PayLine(tenant, unpaid, seq, id, 9_999m)); // ödenmemiş koşu toplamı etkilemez
        }

        statements.Insert(0,
            $"INSERT INTO hr.payroll_runs (id, tenant_id, year, month, rates_id, requested_at, status, paid_at, paid_by, actor_id, terminal, reason_code, correlation_id) VALUES ('{paid}', '{tenant}', 2026, 11, gen_random_uuid(), now(), 'Approved', now(), gen_random_uuid(), gen_random_uuid(), 'T', 'R', gen_random_uuid());");
        statements.Insert(1,
            $"INSERT INTO hr.payroll_runs (id, tenant_id, year, month, rates_id, requested_at, status, actor_id, terminal, reason_code, correlation_id) VALUES ('{unpaid}', '{tenant}', 2026, 10, gen_random_uuid(), now(), 'Approved', gen_random_uuid(), 'T', 'R', gen_random_uuid());");
        await Seed([.. statements]);

        await using var scope = api.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IHrReportQuery>().ForRange(new TenantId(tenant), new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 30), default);

        Assert.Equal(500m, rows.Single(r => r.Department == "Kasa").PayrollNet);
        Assert.Equal(0m, rows.Single(r => r.Department == "Salon").PayrollNet); // 2 kişi: kişisel maaş sızmaz
        Assert.Equal(0m, rows.Single(r => r.Department == "Bar").PayrollNet);
        var other = rows.Single(r => r.Department == "(Diğer)"); // 2 + 3 = 5 kişi: birleşik grup yeterince büyük
        Assert.Equal(("TRY", 2 * 200m + 3 * 10m), (other.Currency, other.PayrollNet));
    }

    [Fact]
    public async Task Accounting_summary_lists_trial_balance_and_income_expense_lines_for_the_range()
    {
        var tenant = Guid.NewGuid();
        var (j1, j2) = (Guid.NewGuid(), Guid.NewGuid());
        string Account(string code, string name, string kind) =>
            $"INSERT INTO accounting.accounts (tenant_id, code, name, kind, is_active, created_at, actor_id, terminal, reason_code, correlation_id) VALUES ('{tenant}', '{code}', '{name}', '{kind}', true, now(), gen_random_uuid(), 'T', 'R', gen_random_uuid());";
        string Journal(Guid id, int number, string date) =>
            $"INSERT INTO accounting.journals (tenant_id, id, number, entry_date, description, source, source_seq, posted_at, actor_id, terminal, reason_code, correlation_id) VALUES ('{tenant}', '{id}', {number}, '{date}', 'x', 'Manual', 0, now(), gen_random_uuid(), 'T', 'R', gen_random_uuid());";
        string Line(Guid journal, int no, string code, decimal amount) =>
            $"INSERT INTO accounting.journal_lines (tenant_id, journal_id, line_no, account_code, currency, amount, rate_try, try_amount) VALUES ('{tenant}', '{journal}', {no}, '{code}', 'TRY', {amount}, 1, {amount});";
        await Seed(
            Account("100", "Kasa", "Asset"), Account("600", "Satış", "Income"), Account("770", "Gider", "Expense"),
            Journal(j1, 1, "2026-11-10"), Line(j1, 1, "100", 100m), Line(j1, 2, "600", -100m),
            Journal(j2, 2, "2026-11-11"), Line(j2, 1, "770", 30m), Line(j2, 2, "100", -30m));

        await using var scope = api.Services.CreateAsyncScope();
        var lines = await scope.ServiceProvider.GetRequiredService<IAccountingSummaryQuery>()
            .Summary(new TenantId(tenant), new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 11), default);

        var cash = lines.Single(l => l.Section == "TrialBalance" && l.AccountCode == "100");
        Assert.Equal((100m, 30m, 70m), (cash.Debit, cash.Credit, cash.Balance));
        Assert.Equal(100m, lines.Single(l => l.Section == "Income").Balance);
        Assert.Equal(30m, lines.Single(l => l.Section == "Expense").Balance);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IAccountingSummaryQuery>().Summary(new TenantId(Guid.NewGuid()), new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 11), default));
    }

    private static string PayLine(Guid tenant, Guid run, int no, Guid employee, decimal net) =>
        $"INSERT INTO hr.payroll_lines (tenant_id, run_id, line_no, employee_id, employee_number, currency, gross, overtime_minutes, overtime_pay, tronc_pay, advance_deduction, other_deduction, income_tax, employee_social, employer_social, net) " +
        $"VALUES ('{tenant}', '{run}', {no}, '{employee}', 'E', 'TRY', {net}, 0, 0, 0, 0, 0, 0, 0, 0, {net});";

    private async Task Seed(params string[] statements)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SET session_replication_role = replica; " + string.Join('\n', statements), connection);
        await command.ExecuteNonQueryAsync();
    }
}
