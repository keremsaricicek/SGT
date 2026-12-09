using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Accounting.Application.Chart;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Application.Reports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Muhasebe (Spec 034-036): gerçek PostgreSQL'de hesap planı, yevmiye, ters kayıt, dönem, eşleme/askı, raporlar ve DB tetikleyicileri.</summary>
public sealed class AccountingApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    private static readonly string[] AllPermissions =
    [
        "accounting.chart:define", "accounting.journal:post", "accounting.reversal:request", "accounting.mapping:propose", "accounting.suspense:reprocess",
        "accounting.period:close", "accounting.trial_balance:view", "accounting.balance_sheet:view", "accounting.income_statement:view",
    ];

    private async Task<HttpClient> Staff(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions.Length == 0 ? AllPermissions : permissions);
        return api.ClientFor(user);
    }

    private static string Code() => $"{Random.Shared.Next(100, 999)}{Random.Shared.Next(1000, 9999)}";

    private static async Task<(string Cash, string Revenue)> Accounts(HttpClient client)
    {
        var (cash, revenue) = (Code(), Code());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = cash, name = "Kasa", kind = "Asset", reasonCode = "ACC" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = revenue, name = "Satış", kind = "Income", reasonCode = "ACC" })).StatusCode);
        return (cash, revenue);
    }

    private static object[] Lines(string debit, string credit, decimal amount, string currency = "TRY") => new object[]
    {
        new { accountCode = debit, currency, side = "Debit", amount, memo = (string?)null },
        new { accountCode = credit, currency, side = "Credit", amount, memo = (string?)null },
    };

    private static Task<HttpResponseMessage> Post(HttpClient client, Guid id, string debit, string credit, decimal amount, DateOnly? date = null, string currency = "TRY") =>
        client.PostAsJsonAsync("/api/v1/accounting/journals", new { journalId = id, entryDate = date ?? Today, description = "Test kaydı", lines = Lines(debit, credit, amount, currency), reasonCode = "ACC" });

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2));

    [Fact]
    public async Task Standard_chart_loads_once_and_journal_is_posted_numbered_idempotent_and_listed_by_cursor()
    {
        var staff = await Staff();
        var seed = await staff.PostAsJsonAsync("/api/v1/accounting/accounts/seed-standard", new { reasonCode = "ACC" });
        var again = await staff.PostAsJsonAsync("/api/v1/accounting/accounts/seed-standard", new { reasonCode = "ACC" });
        var first = (await seed.Content.ReadFromJsonAsync<SeedResult>())!;
        var second = (await again.Content.ReadFromJsonAsync<SeedResult>())!;
        Assert.True(first.Added > 0 || first.AlreadyPresent > 0);
        Assert.Equal(0, second.Added);

        var page = (await staff.GetFromJsonAsync<AccountPage>("/api/v1/accounting/accounts?limit=5"))!;
        Assert.Equal(5, page.Items.Count);
        Assert.NotNull(page.NextCursor);
        var next = (await staff.GetFromJsonAsync<AccountPage>($"/api/v1/accounting/accounts?limit=5&cursor={page.NextCursor}"))!;
        Assert.True(string.CompareOrdinal(next.Items[0].Code, page.Items[^1].Code) > 0);

        var (cash, revenue) = await Accounts(staff);
        var id = Guid.NewGuid();
        var posted = await Post(staff, id, cash, revenue, 125.50m);
        var replay = await Post(staff, id, cash, revenue, 125.50m);
        var mismatch = await Post(staff, id, cash, revenue, 99m);
        Assert.Equal(HttpStatusCode.Created, posted.StatusCode);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);

        var view = (await staff.GetFromJsonAsync<JournalView>($"/api/v1/accounting/journals/{id}"))!;
        Assert.True(view.Number > 0);
        Assert.Equal(125.50m, view.Lines.Single(l => l.AccountCode == cash).Debit);
        Assert.Equal(125.50m, view.Lines.Single(l => l.AccountCode == revenue).Credit);

        var second2 = Guid.NewGuid();
        await Post(staff, second2, cash, revenue, 1m);
        var list = (await staff.GetFromJsonAsync<JournalPage>($"/api/v1/accounting/journals?accountCode={cash}&limit=1"))!;
        Assert.Single(list.Items);
        Assert.Equal(second2, list.Items[0].Id);
        var rest = (await staff.GetFromJsonAsync<JournalPage>($"/api/v1/accounting/journals?accountCode={cash}&limit=1&cursor={list.NextCursor}"))!;
        Assert.Equal(id, Assert.Single(rest.Items).Id);
        Assert.Equal(view.Number + 1, list.Items[0].Number);
    }

    [Fact]
    public async Task Invalid_journals_are_rejected_and_permissions_are_enforced()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);

        var unbalanced = await staff.PostAsJsonAsync("/api/v1/accounting/journals", new
        {
            journalId = Guid.NewGuid(), entryDate = Today, description = "x",
            lines = new[] { new { accountCode = cash, currency = "TRY", side = "Debit", amount = 10m, memo = (string?)null }, new { accountCode = revenue, currency = "TRY", side = "Credit", amount = 9m, memo = (string?)null } },
            reasonCode = "ACC",
        });
        var oneLine = await staff.PostAsJsonAsync("/api/v1/accounting/journals", new
        {
            journalId = Guid.NewGuid(), entryDate = Today, description = "x", lines = new[] { new { accountCode = cash, currency = "TRY", side = "Debit", amount = 10m, memo = (string?)null } }, reasonCode = "ACC",
        });
        var unknownAccount = await Post(staff, Guid.NewGuid(), cash, "9999999999", 5m);
        var noRate = await Post(staff, Guid.NewGuid(), cash, revenue, 5m, currency: "GBP");
        var noPermission = await (await Staff("accounting.trial_balance:view")).PostAsJsonAsync("/api/v1/accounting/journals", new { journalId = Guid.NewGuid(), entryDate = Today, description = "x", lines = Lines(cash, revenue, 1m), reasonCode = "ACC" });

        Assert.Equal(HttpStatusCode.BadRequest, unbalanced.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, oneLine.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownAccount.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noRate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noPermission.StatusCode);
    }

    [Fact]
    public async Task Foreign_currency_journal_uses_configured_mid_rate()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        await api.ClientFor(ApiFactory.SuperAdmin).PostAsJsonAsync("/api/v1/configuration/exchange-rates", new { currency = "EUR", buy = 36m, sell = 38m, reasonCode = "DAILY_RATE" });

        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Post(staff, id, cash, revenue, 10m, currency: "EUR")).StatusCode);

        var view = (await staff.GetFromJsonAsync<JournalView>($"/api/v1/accounting/journals/{id}"))!;
        Assert.All(view.Lines, l => Assert.Equal(37m, l.RateTry));
        Assert.Equal(370m, view.Lines.Single(l => l.Debit > 0).TryAmount);
    }

    [Fact]
    public async Task Reversal_is_four_eyes_creates_exact_opposite_once_and_period_lock_blocks_all_writes()
    {
        var maker = await Staff();
        var checker = await Staff("accounting.reversal:approve", "accounting.journal:post");
        var (cash, revenue) = await Accounts(maker);
        var id = Guid.NewGuid();
        await Post(maker, id, cash, revenue, 300m);

        var requestId = Guid.NewGuid();
        var requested = await maker.PostAsJsonAsync($"/api/v1/accounting/journals/{id}/reversal-requests", new { requestId, entryDate = Today, reasonCode = "FIX" });
        var duplicate = await maker.PostAsJsonAsync($"/api/v1/accounting/journals/{id}/reversal-requests", new { requestId = Guid.NewGuid(), entryDate = Today, reasonCode = "FIX" });
        Assert.Equal(HttpStatusCode.Created, requested.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var self = await ApproveAs(maker, requestId, true);
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAs(maker, requestId, true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        var approved = await ApproveAs(checker, requestId, true);
        var twice = await ApproveAs(checker, requestId, true);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);

        var list = (await maker.GetFromJsonAsync<JournalPage>($"/api/v1/accounting/journals?accountCode={cash}"))!;
        Assert.Equal(2, list.Items.Count);
        var reversal = (await maker.GetFromJsonAsync<JournalView>($"/api/v1/accounting/journals/{list.Items[0].Id}"))!;
        Assert.Equal(id, reversal.ReversesJournalId);
        Assert.Equal(300m, reversal.Lines.Single(l => l.AccountCode == cash).Credit);

        // Ters kayıt tekrar ters çevrilemez.
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync($"/api/v1/accounting/journals/{reversal.Id}/reversal-requests", new { requestId = Guid.NewGuid(), entryDate = Today, reasonCode = "FIX" })).StatusCode);

        // Dönem kilidi (diğer testleri etkilememesi için ileri bir ay): kapatılan aya elle kayıt ve ters kayıt talebi reddedilir.
        var closeId = Guid.NewGuid();
        var locked = new DateOnly(2031, 5, 10);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2031/5/close", new { requestId = closeId, reasonCode = "MONTH_END" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2031/5/close", new { requestId = closeId, reasonCode = "MONTH_END" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2031/5/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(maker, Guid.NewGuid(), cash, revenue, 1m, locked)).StatusCode);
        var other = Guid.NewGuid();
        await Post(maker, other, cash, revenue, 5m);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync($"/api/v1/accounting/journals/{other}/reversal-requests", new { requestId = Guid.NewGuid(), entryDate = locked, reasonCode = "FIX" })).StatusCode);
        var periods = (await maker.GetFromJsonAsync<PeriodPage>("/api/v1/accounting/periods"))!;
        Assert.Contains(periods.Items, p => p.Year == 2031 && p.Month == 5);
    }

    private static async Task<HttpResponseMessage> ApproveAs(HttpClient client, Guid requestId, bool approve) =>
        await client.PostAsJsonAsync($"/api/v1/accounting/reversals/{requestId}/decision", new { approve, reasonCode = "FIX" });

    [Fact]
    public async Task Parallel_approvals_of_the_same_reversal_write_exactly_one_reversal()
    {
        var maker = await Staff();
        var checkers = new[] { await Staff("accounting.reversal:approve"), await Staff("accounting.reversal:approve"), await Staff("accounting.reversal:approve") };
        var (cash, revenue) = await Accounts(maker);
        var id = Guid.NewGuid();
        await Post(maker, id, cash, revenue, 50m);
        var requestId = Guid.NewGuid();
        await maker.PostAsJsonAsync($"/api/v1/accounting/journals/{id}/reversal-requests", new { requestId, entryDate = Today, reasonCode = "FIX" });

        var results = await Task.WhenAll(checkers.Select(c => ApproveAs(c, requestId, true)));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.journals WHERE reverses_journal_id = '{id}'"));
    }

    [Fact]
    public async Task Parallel_posts_with_the_same_journal_id_create_one_journal()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var id = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(staff, id, cash, revenue, 7m)));

        Assert.All(results, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        Assert.Contains(results, r => r.StatusCode == HttpStatusCode.Created);
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.journals WHERE id = '{id}'"));
    }

    [Fact]
    public async Task Journal_numbers_are_gapless_in_parallel()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var ids = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToList();

        var results = await Task.WhenAll(ids.Select(i => Post(staff, i, cash, revenue, 2m)));

        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Conflict), r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        await using var connection = await Open();
        Assert.Equal(0L, await Scalar(connection, "SELECT (max(number) - count(*)) FROM accounting.journals WHERE tenant_id = '" + ApiFactory.Tenant.Value + "'"));
    }

    [Fact]
    public async Task Database_enforces_append_only_balance_min_lines_period_and_reversal_shape()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var id = Guid.NewGuid();
        await Post(staff, id, cash, revenue, 40m);
        await using var connection = await Open();

        await AssertRejected(connection, $"UPDATE accounting.journals SET description = 'x' WHERE id = '{id}'");
        await AssertRejected(connection, $"DELETE FROM accounting.journals WHERE id = '{id}'");
        await AssertRejected(connection, $"UPDATE accounting.journal_lines SET amount = 1 WHERE journal_id = '{id}'");
        await AssertRejected(connection, $"DELETE FROM accounting.journal_lines WHERE journal_id = '{id}'");
        await AssertRejected(connection, $"UPDATE accounting.accounts SET kind = 'Expense' WHERE code = '{cash}'");
        await AssertRejected(connection, $"UPDATE accounting.accounts SET name = 'Başka' WHERE code = '{cash}'");
        await AssertRejected(connection, $"DELETE FROM accounting.accounts WHERE code = '{cash}'");

        // Dengesiz satırlar ve tek satır işlem sonunda reddedilir.
        await AssertCommitRejected(connection, id2 => [Header(id2), Line(id2, 1, cash, 10m), Line(id2, 2, revenue, -9m)]);
        await AssertCommitRejected(connection, id2 => [Header(id2), Line(id2, 1, cash, 10m)]);
        await AssertCommitRejected(connection, id2 => [Header(id2), Line(id2, 1, cash, 10m), Line(id2, 2, revenue, -10m), Line(id2, 3, cash, 5m, "EUR"), Line(id2, 4, revenue, -4m, "EUR")]);

        // Ters kayıt orijinalin tam tersi olmalı.
        await AssertCommitRejected(connection, id2 => [Header(id2, "Reversal", reverses: id), Line(id2, 1, cash, -39m), Line(id2, 2, revenue, 39m)]);
        await AssertCommitRejected(connection, id2 => [Header(id2, "Reversal", reverses: id), Line(id2, 1, cash, -40m), Line(id2, 2, "9999999999", 40m)]);

        // Geçerli tam ters kayıt yazılabilir; ikincisi tekil indeksle reddedilir.
        var good = Guid.NewGuid();
        await ExecuteCommit(connection, [Header(good, "Reversal", reverses: id), Line(good, 1, cash, -40m), Line(good, 2, revenue, 40m)]);
        await AssertCommitRejected(connection, id2 => [Header(id2, "Reversal", reverses: id), Line(id2, 1, cash, -40m), Line(id2, 2, revenue, 40m)]);

        // Para birimi / tutar kısıtları.
        await AssertCommitRejected(connection, id2 => [Header(id2), Line(id2, 1, cash, 10m, "JPY"), Line(id2, 2, revenue, -10m, "JPY")]);
        await AssertCommitRejected(connection, id2 => [Header(id2), Line(id2, 1, cash, 0m), Line(id2, 2, revenue, 0m)]);
    }

    [Fact]
    public async Task Database_blocks_inserts_into_closed_period_and_period_locks_are_append_only()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var closeId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/accounting/periods/2030/3/close", new { requestId = closeId, reasonCode = "MONTH_END" })).StatusCode);
        await using var connection = await Open();

        await AssertRejected(connection, $"UPDATE accounting.period_locks SET month = 4 WHERE id = '{closeId}'");
        await AssertRejected(connection, $"DELETE FROM accounting.period_locks WHERE id = '{closeId}'");
        await AssertCommitRejected(connection, id2 => [Header(id2, date: "2030-03-15"), Line(id2, 1, cash, 1m), Line(id2, 2, revenue, -1m)]);
        var open = Guid.NewGuid();
        await ExecuteCommit(connection, [Header(open, date: "2030-04-01"), Line(open, 1, cash, 1m), Line(open, 2, revenue, -1m)]);
        var apiRejected = await Post(staff, Guid.NewGuid(), cash, revenue, 1m, new DateOnly(2030, 3, 31));
        Assert.Equal(HttpStatusCode.Conflict, apiRejected.StatusCode);
    }

    [Fact]
    public async Task Decided_mapping_and_reversal_rows_cannot_be_changed_and_suspense_only_moves_open_to_resolved()
    {
        var (maker, checker) = (await Staff(), await Staff("accounting.mapping:approve"));
        var (cash, revenue) = await Accounts(maker);
        var proposalId = Guid.NewGuid();
        await maker.PostAsJsonAsync("/api/v1/accounting/mappings/proposals", new { requestId = proposalId, sourceKey = "marker.Repaid", debitAccount = cash, creditAccount = revenue, reasonCode = "SETUP" });
        await using var connection = await Open();

        await AssertRejected(connection, $"UPDATE accounting.mapping_proposals SET debit_account = '{revenue}' WHERE id = '{proposalId}'");
        await AssertRejected(connection, $"UPDATE accounting.mapping_proposals SET status = 'Approved', decided_by = actor_id, decided_at = now(), decision_terminal = 'T', decision_reason_code = 'X', decision_correlation_id = gen_random_uuid() WHERE id = '{proposalId}'");
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/accounting/mappings/proposals/{proposalId}/decision", new { approve = true, reasonCode = "SETUP" })).StatusCode);
        await AssertRejected(connection, $"UPDATE accounting.mapping_proposals SET status = 'Rejected' WHERE id = '{proposalId}'");
        await AssertRejected(connection, $"UPDATE accounting.mapping_proposals SET credit_account = '{cash}' WHERE id = '{proposalId}'");
        await AssertRejected(connection, $"DELETE FROM accounting.mapping_proposals WHERE id = '{proposalId}'");
    }

    [Fact]
    public async Task Unmapped_events_go_to_suspense_then_reprocess_after_four_eyes_mapping_and_replay_is_idempotent()
    {
        var staff = await Staff();
        var checker = await Staff("accounting.mapping:approve");
        var (cash, revenue) = await Accounts(staff);
        var marker = new MarkerChangedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, new AuditContext(UserId.New(), "KASA-1", ReasonCode.Of("MARKER"), Guid.NewGuid()),
            Guid.NewGuid(), Guid.NewGuid(), "Approved", "TRY", 500m, Today, null, 0m, Guid.NewGuid());

        await Dispatch(marker);
        await Dispatch(marker);
        var suspense = (await staff.GetFromJsonAsync<SuspensePage>("/api/v1/accounting/suspense?status=Open&limit=100"))!;
        var item = Assert.Single(suspense.Items, i => i.SourceEventId == marker.EventId);
        Assert.Equal("Unmapped", item.Reason);
        Assert.Equal(500m, item.Amount);

        var proposalId = Guid.NewGuid();
        var propose = await staff.PostAsJsonAsync("/api/v1/accounting/mappings/proposals", new { requestId = proposalId, sourceKey = "marker.Approved", debitAccount = cash, creditAccount = revenue, reasonCode = "SETUP" });
        Assert.Equal(HttpStatusCode.Created, propose.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync($"/api/v1/accounting/mappings/proposals/{proposalId}/decision", new { approve = true, reasonCode = "SETUP" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/accounting/mappings/proposals/{proposalId}/decision", new { approve = true, reasonCode = "SETUP" })).StatusCode);
        var active = (await staff.GetFromJsonAsync<List<MappingView>>("/api/v1/accounting/mappings"))!;
        Assert.Contains(active, m => m.SourceKey == "marker.Approved" && m.DebitAccount == cash);

        var reprocess = await staff.PostAsJsonAsync("/api/v1/accounting/suspense/reprocess", new { reasonCode = "SETUP" });
        Assert.Equal(HttpStatusCode.OK, reprocess.StatusCode);
        var after = (await staff.GetFromJsonAsync<SuspensePage>("/api/v1/accounting/suspense?status=Resolved&limit=100"))!;
        var resolved = Assert.Single(after.Items, i => i.SourceEventId == marker.EventId);
        Assert.NotNull(resolved.JournalId);

        await Dispatch(marker);
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.journals WHERE source_event_id = '{marker.EventId}'"));
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.suspense_items WHERE source_event_id = '{marker.EventId}'"));
        await AssertRejected(connection, $"UPDATE accounting.suspense_items SET amount = 1 WHERE source_event_id = '{marker.EventId}'");
        await AssertRejected(connection, $"UPDATE accounting.suspense_items SET status = 'Open', journal_id = NULL, resolved_at = NULL, resolved_by = NULL WHERE source_event_id = '{marker.EventId}'");
        await AssertRejected(connection, $"DELETE FROM accounting.suspense_items WHERE source_event_id = '{marker.EventId}'");

        // Denetim olayları (istek, eşleme, askı, yevmiye) yayımlanır.
        Assert.True(await Scalar(connection, "SELECT count(*) FROM accounting.outbox_messages WHERE type LIKE '%AccountingChangedV1%'") >= 5);
    }

    [Fact]
    public async Task Fb_cash_sale_flows_from_the_real_outbox_to_a_balanced_journal_with_configured_tax_split()
    {
        var staff = await Staff();
        var checker = await Staff("accounting.mapping:approve");
        var (cash, revenue) = await Accounts(staff);
        var tax = Code();
        await staff.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = tax, name = "Hesaplanan KDV", kind = "Liability", reasonCode = "ACC" });
        var proposalId = Guid.NewGuid();
        await staff.PostAsJsonAsync("/api/v1/accounting/mappings/proposals", new { requestId = proposalId, sourceKey = "fb.cash_received", debitAccount = cash, creditAccount = revenue, taxRatePercent = 10m, taxAccount = tax, reasonCode = "SETUP" });
        await checker.PostAsJsonAsync($"/api/v1/accounting/mappings/proposals/{proposalId}/decision", new { approve = true, reasonCode = "SETUP" });

        var admin = UserId.New();
        await api.AddUser(admin);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), admin, "fb.outlets:define", "fb.menu:define", "fb.tabs:open", "fb.tabs:add_line", "fb.tabs:close", "fb.tabs:view", "fb.menu:view");
        var fb = api.ClientFor(admin);
        var (outlet, burger, tab, payment) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await fb.PostAsJsonAsync("/api/v1/fb/outlets", new { outletId = outlet, code = $"A{Guid.NewGuid():N}"[..10], name = "Bar", kind = "CasinoBar", reasonCode = "FB" });
        await fb.PostAsJsonAsync("/api/v1/fb/menu", new { itemId = burger, name = "Burger", category = "Yemek", currency = "TRY", price = 110m, taxRatePercent = 10m, reasonCode = "FB" });
        await fb.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 1", currency = "TRY", reasonCode = "FB" });
        await fb.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = Guid.NewGuid(), menuItemId = burger, quantity = 1, reasonCode = "FB" });
        var close = await fb.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = payment, method = "Cash", amount = 110m } }, reasonCode = "FB" });
        Assert.True(close.IsSuccessStatusCode);

        await using var connection = await Open();
        var count = await Eventually.Until(() => Scalar(connection, $"SELECT count(*) FROM accounting.journals j WHERE j.source_key = 'fb.cash_received' AND j.description LIKE '%{tab}%'"), n => n >= 1);
        Assert.Equal(1L, count);
        Assert.Equal(3L, await Scalar(connection, $"SELECT count(*) FROM accounting.journal_lines l JOIN accounting.journals j ON j.id = l.journal_id WHERE j.description LIKE '%{tab}%'"));
        Assert.Equal(-10m, await Decimal(connection, $"SELECT amount FROM accounting.journal_lines WHERE account_code = '{tax}' AND journal_id IN (SELECT id FROM accounting.journals WHERE description LIKE '%{tab}%')"));
        Assert.Equal(-100m, await Decimal(connection, $"SELECT amount FROM accounting.journal_lines WHERE account_code = '{revenue}' AND journal_id IN (SELECT id FROM accounting.journals WHERE description LIKE '%{tab}%')"));
    }

    [Fact]
    public async Task Reports_are_consistent_across_trial_balance_balance_sheet_and_income_statement()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var (capital, expense) = (Code(), Code());
        await staff.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = capital, name = "Sermaye", kind = "Equity", reasonCode = "ACC" });
        await staff.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = expense, name = "Gider", kind = "Expense", reasonCode = "ACC" });
        var today = Today;
        // Dönem öncesi: sermaye 1000. Dönemde: satış 300, gider 100 (nakit).
        await Post(staff, Guid.NewGuid(), cash, capital, 1000m, today.AddDays(-40));
        await Post(staff, Guid.NewGuid(), cash, revenue, 300m, today);
        await Post(staff, Guid.NewGuid(), expense, cash, 100m, today);

        var from = today.AddDays(-5);
        var trial = (await staff.GetFromJsonAsync<TrialBalance>($"/api/v1/accounting/reports/trial-balance?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}"))!;
        var cashLine = trial.Lines.Single(l => l.AccountCode == cash && l.Currency == "TRY");
        Assert.Equal((1000m, 300m, 100m, 1200m), (cashLine.Opening, cashLine.Debit, cashLine.Credit, cashLine.Closing));
        Assert.All(trial.Totals, t => Assert.True(t.IsBalanced));

        var sheet = (await staff.GetFromJsonAsync<BalanceSheet>($"/api/v1/accounting/reports/balance-sheet?asOf={today:yyyy-MM-dd}"))!;
        Assert.All(sheet.Totals, t => Assert.True(t.IsBalanced, $"{t.Currency}: {t.Assets} != {t.LiabilitiesAndEquity} + {t.NetResult}"));
        Assert.Equal(1200m, sheet.Assets.Single(a => a.AccountCode == cash).Amount);
        Assert.Equal(1000m, sheet.Equity.Single(a => a.AccountCode == capital).Amount);

        var income = (await staff.GetFromJsonAsync<IncomeStatement>($"/api/v1/accounting/reports/income-statement?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}"))!;
        Assert.Equal(300m, income.Income.Single(l => l.AccountCode == revenue).Amount);
        Assert.Equal(100m, income.Expense.Single(l => l.AccountCode == expense).Amount);

        // Geçmiş tarihli bilanço dönem hareketlerini içermez; geçersiz aralık reddedilir.
        var past = (await staff.GetFromJsonAsync<BalanceSheet>($"/api/v1/accounting/reports/balance-sheet?asOf={today.AddDays(-20):yyyy-MM-dd}"))!;
        Assert.Equal(1000m, past.Assets.Single(a => a.AccountCode == cash).Amount);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.GetAsync($"/api/v1/accounting/reports/trial-balance?from={today:yyyy-MM-dd}&to={from:yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Staff("accounting.journal:post")).GetAsync($"/api/v1/accounting/reports/balance-sheet?asOf={today:yyyy-MM-dd}")).StatusCode);
    }

    [Fact]
    public async Task Tenants_do_not_see_each_others_accounts()
    {
        var staff = await Staff();
        var otherTenant = new TenantId(Guid.NewGuid());
        var code = Code();
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<DefineAccountCommand>>();
            var audit = new AuditContext(UserId.New(), "T", ReasonCode.Of("ACC"), Guid.NewGuid());
            Assert.True((await handler.Handle(new DefineAccountCommand(otherTenant, code, "Başka tenant", Sgt.Modules.Accounting.Domain.AccountKind.Asset, audit), default)).IsSuccess);
        }

        var page = (await staff.GetFromJsonAsync<AccountPage>("/api/v1/accounting/accounts?limit=100"))!;
        Assert.DoesNotContain(page.Items, a => a.Code == code);
    }

    [Fact]
    public async Task Unsupported_currency_event_is_kept_in_suspense_not_dead_lettered()
    {
        var staff = await Staff();
        var marker = new MarkerChangedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, new AuditContext(UserId.New(), "KASA-1", ReasonCode.Of("MARKER"), Guid.NewGuid()),
            Guid.NewGuid(), Guid.NewGuid(), "Approved", "JPY", 500m, Today, null, 0m, Guid.NewGuid());

        await Dispatch(marker); // fırlatmamalı: askı satırı geçerli kalır

        var suspense = (await staff.GetFromJsonAsync<SuspensePage>("/api/v1/accounting/suspense?status=Open&limit=100"))!;
        var item = Assert.Single(suspense.Items, i => i.SourceEventId == marker.EventId);
        Assert.Equal(("UnsupportedCurrency", "JPY"), (item.Reason, item.Currency));
    }

    [Fact]
    public async Task Database_blocks_late_lines_on_existing_journals_and_try_imbalance()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var id = Guid.NewGuid();
        await Post(staff, id, cash, revenue, 10m);
        await using var connection = await Open();

        // V3: var olan yevmiyeye sonradan (ayrı işlemde) dengeli çift satır eklenemez.
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteCommit(connection, [Line(id, 3, cash, 5m), Line(id, 4, revenue, -5m)]));
        Assert.Equal(2L, await Scalar(connection, $"SELECT count(*) FROM accounting.journal_lines WHERE journal_id = '{id}'"));

        // V2: para birimi bazında dengeli ama TRY karşılıkları dengesiz yevmiye reddedilir; dengeli olanı yazılır.
        string EurLine(Guid j, int no, string account, string amount, string tryAmount) =>
            $"INSERT INTO accounting.journal_lines (tenant_id, journal_id, line_no, account_code, currency, amount, rate_try, try_amount, memo) VALUES ('{ApiFactory.Tenant.Value}', '{j}', {no}, '{account}', 'EUR', {amount}, 1.005, {tryAmount}, NULL)";
        await AssertCommitRejected(connection, j => [Header(j), EurLine(j, 1, cash, "1.00", "1.01"), EurLine(j, 2, revenue, "-1.00", "-1.00")]);
        var good = Guid.NewGuid();
        await ExecuteCommit(connection, [Header(good), EurLine(good, 1, cash, "1.00", "1.01"), EurLine(good, 2, revenue, "-1.00", "-1.01")]);
    }

    [Fact]
    public async Task Eur_journal_with_rounding_keeps_the_try_side_balanced_end_to_end()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var other = Code();
        await staff.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = other, name = "Vergi", kind = "Liability", reasonCode = "ACC" });
        await api.ClientFor(ApiFactory.SuperAdmin).PostAsJsonAsync("/api/v1/configuration/exchange-rates", new { currency = "EUR", buy = 1.00m, sell = 1.01m, reasonCode = "DAILY_RATE" });
        var id = Guid.NewGuid();
        var response = await staff.PostAsJsonAsync("/api/v1/accounting/journals", new
        {
            journalId = id, entryDate = new DateOnly(2032, 5, 10), description = "Bölünmüş", reasonCode = "ACC",
            lines = new object[]
            {
                new { accountCode = cash, currency = "EUR", side = "Debit", amount = 1.00m, memo = (string?)null },
                new { accountCode = revenue, currency = "EUR", side = "Credit", amount = 0.33m, memo = (string?)null },
                new { accountCode = revenue, currency = "EUR", side = "Credit", amount = 0.33m, memo = (string?)null },
                new { accountCode = other, currency = "EUR", side = "Credit", amount = 0.34m, memo = (string?)null },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var view = (await staff.GetFromJsonAsync<JournalView>($"/api/v1/accounting/journals/{id}"))!;
        Assert.Equal(view.Lines.Sum(l => l.Debit), view.Lines.Sum(l => l.Credit));
        Assert.Equal(view.Lines.Where(l => l.Debit > 0).Sum(l => l.TryAmount), view.Lines.Where(l => l.Credit > 0).Sum(l => -l.TryAmount));
        var trial = (await staff.GetFromJsonAsync<TrialBalance>("/api/v1/accounting/reports/trial-balance?from=2032-05-01&to=2032-05-31"))!;
        Assert.True(trial.TryTotal.IsBalanced);
        var sheet = (await staff.GetFromJsonAsync<BalanceSheet>("/api/v1/accounting/reports/balance-sheet?asOf=2032-05-31"))!;
        Assert.True(sheet.IsBalancedTry);
    }

    [Fact]
    public async Task Period_close_writes_an_append_only_balance_summary_and_reports_stay_identical()
    {
        var staff = await Staff();
        var (cash, revenue) = await Accounts(staff);
        var (capital, expense) = (Code(), Code());
        await staff.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = capital, name = "Sermaye", kind = "Equity", reasonCode = "ACC" });
        await staff.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = expense, name = "Gider", kind = "Expense", reasonCode = "ACC" });
        await Post(staff, Guid.NewGuid(), cash, capital, 1000m, new DateOnly(2031, 1, 10));
        await Post(staff, Guid.NewGuid(), cash, revenue, 300m, new DateOnly(2031, 2, 5));
        await Post(staff, Guid.NewGuid(), expense, cash, 100m, new DateOnly(2031, 2, 20));
        await Post(staff, Guid.NewGuid(), cash, revenue, 40m, new DateOnly(2031, 3, 3));
        string[] reports =
        [
            "trial-balance?from=2031-03-01&to=2031-03-31", "trial-balance?from=2031-02-15&to=2031-04-30", "trial-balance?from=2031-01-01&to=2031-03-31",
            "balance-sheet?asOf=2031-01-31", "balance-sheet?asOf=2031-02-28", "balance-sheet?asOf=2031-03-31", "income-statement?from=2031-02-01&to=2031-03-31",
        ];
        async Task<string[]> Snapshot()
        {
            var all = new List<string>();
            foreach (var report in reports)
            {
                all.Add(await staff.GetStringAsync($"/api/v1/accounting/reports/{report}"));
            }

            return [.. all];
        }

        var before = await Snapshot();

        // Şubat kapanır (Ocak açık): boşluklu kilitler; sonra Ocak. Raporlar her adımda birebir aynı kalır.
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/accounting/periods/2031/2/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);
        Assert.Equal(before, await Snapshot());
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/accounting/periods/2031/1/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);
        Assert.Equal(before, await Snapshot());

        await using var connection = await Open();
        Assert.True(await Scalar(connection, $"SELECT count(*) FROM accounting.period_balances WHERE tenant_id = '{ApiFactory.Tenant.Value}' AND year = 2031 AND account_code IN ('{cash}', '{revenue}', '{capital}', '{expense}')") >= 4);
        Assert.Equal(1300m - 100m + 0m, await Decimal(connection, $"SELECT COALESCE(SUM(amount), 0) FROM accounting.period_balances WHERE year = 2031 AND month IN (1, 2) AND account_code = '{cash}'"));
        await AssertRejected(connection, $"UPDATE accounting.period_balances SET amount = 1 WHERE account_code = '{cash}'");
        await AssertRejected(connection, $"DELETE FROM accounting.period_balances WHERE account_code = '{cash}'");

        // Özet yalnız kilitle aynı işlemde yazılır: sonradan sahte özet eklenemez.
        await AssertRejected(connection, $"INSERT INTO accounting.period_balances (tenant_id, year, month, account_code, currency, amount, try_amount) VALUES ('{ApiFactory.Tenant.Value}', 2031, 3, '{cash}', 'TRY', 1, 1)");
    }

    private async Task Dispatch(IIntegrationEvent e)
    {
        var dispatcher = api.Services.GetRequiredService<IntegrationEventDispatcher>();
        await dispatcher.Dispatch(e, default);
    }

    private async Task<NpgsqlConnection> Open()
    {
        var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<long> Scalar(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<decimal> Decimal(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (decimal)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }

    private static string Header(Guid id, string source = "Manual", Guid? reverses = null, string date = "2026-12-04") =>
        "WITH n AS (INSERT INTO accounting.journal_counters (tenant_id, last_number) VALUES ('" + ApiFactory.Tenant.Value + "', 1) "
        + "ON CONFLICT (tenant_id) DO UPDATE SET last_number = accounting.journal_counters.last_number + 1 RETURNING last_number) "
        + "INSERT INTO accounting.journals (tenant_id, id, number, entry_date, description, source, source_key, source_event_id, source_seq, reverses_journal_id, posted_at, actor_id, terminal, reason_code, correlation_id) "
        + $"SELECT '{ApiFactory.Tenant.Value}', '{id}', n.last_number, '{date}', 'sql', '{source}', NULL, NULL, 0, {(reverses is { } r ? $"'{r}'" : "NULL")}, now(), gen_random_uuid(), 'T', 'ACC', gen_random_uuid() FROM n";

    private static string Line(Guid id, int no, string account, decimal amount, string currency = "TRY") =>
        $"INSERT INTO accounting.journal_lines (tenant_id, journal_id, line_no, account_code, currency, amount, rate_try, try_amount, memo) "
        + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"VALUES ('{ApiFactory.Tenant.Value}', '{id}', {no}, '{account}', '{currency}', {amount}, 1, {amount}, NULL)");

    private static async Task ExecuteCommit(NpgsqlConnection connection, IEnumerable<string> statements)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var sql in statements)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }

    private static async Task AssertCommitRejected(NpgsqlConnection connection, Func<Guid, string[]> statements)
    {
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteCommit(connection, statements(id)));
        Assert.Equal(0L, await Scalar(connection, $"SELECT count(*) FROM accounting.journals WHERE id = '{id}'"));
    }
}
