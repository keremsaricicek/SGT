using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.HumanResources.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Denetim 2026-12-05: ödenen bordro ve onaylı avans Finance'te görünür; nakit açık vardiya + çekmeceden çıkar; DB tetikleyicileri kaydı korur.</summary>
public sealed class StaffPayoutApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    [Fact]
    public async Task Paid_payroll_and_advance_become_pending_payouts_paid_in_cash_from_a_shift_or_marked_bank_once()
    {
        var run = Guid.NewGuid();
        var advance = Guid.NewGuid();
        var audit = new AuditContext(UserId.New(), "IK-1", ReasonCode.Of("HR"), Guid.NewGuid());
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var payroll = new PayrollPaidV1(Guid.NewGuid(), audit.CorrelationId, DateTimeOffset.UtcNow, ApiFactory.Tenant, audit, run, 2026, 11, [new PayrollTotalDto("TRY", 2, 12_000m, 0, 0, 0, 0, 0, 0, 0, 3_000m)]);
            await scope.ServiceProvider.GetServices<IIntegrationEventHandler<PayrollPaidV1>>().OfType<PayrollPaidConsumer>().Single().Handle(payroll, default);
        }

        await using (var scope = api.Services.CreateAsyncScope())
        {
            var approved = new StaffAdvanceApprovedV1(Guid.NewGuid(), audit.CorrelationId, DateTimeOffset.UtcNow, ApiFactory.Tenant, audit, advance, "E000001", "TRY", 500m, 2);
            var consumer = scope.ServiceProvider.GetServices<IIntegrationEventHandler<StaffAdvanceApprovedV1>>().OfType<StaffAdvanceApprovedConsumer>().Single();
            await consumer.Handle(approved, default);
        }

        var cashier = UserId.New();
        await api.AddUser(cashier);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), cashier, "cage.shift:open", "cage.summary:view", "cage.staff_payouts:view", "cage.staff_payouts:apply");
        var client = api.ClientFor(cashier);
        var opened = await client.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 10_000m } }, reasonCode = "SHIFT_START" });
        var shift = (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;

        var pending = (await client.GetFromJsonAsync<StaffPayoutPage>("/api/v1/staff-payouts?status=Pending"))!;
        var payrollPayout = Assert.Single(pending.Items, i => i.SourceId == run);
        var advancePayout = Assert.Single(pending.Items, i => i.SourceId == advance);
        Assert.Equal((3_000m, "Payroll"), (payrollPayout.Amount, payrollPayout.Kind));

        // Nakit: vardiya şart; banka: vardiya verilmez. Çekmece yetmezse reddedilir.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/staff-payouts/{payrollPayout.Id}/apply", new { method = "Cash", reasonCode = "HR_PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"/api/v1/staff-payouts/{payrollPayout.Id}/apply", new { method = "Cash", shiftId = shift, reasonCode = "HR_PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"/api/v1/staff-payouts/{payrollPayout.Id}/apply", new { method = "Cash", shiftId = shift, reasonCode = "HR_PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"/api/v1/staff-payouts/{advancePayout.Id}/apply", new { method = "Bank", reasonCode = "HR_PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/staff-payouts/{advancePayout.Id}/apply", new { method = "Cash", shiftId = shift, reasonCode = "HR_PAY" })).StatusCode);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{payrollPayout.Id}' AND type = 'StaffPayout' AND shift_id = '{shift}' AND amount = 3000"));
        Assert.Equal(0L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{advancePayout.Id}'"));
        var summary = (await client.GetFromJsonAsync<ShiftSummary>($"/api/v1/cage/shifts/{shift}"))!;
        Assert.Equal(7_000m, summary.Balances.Single(b => b.Instrument == "Cash" && b.Currency == "TRY").Expected);

        // Kayıt silinemez, uygulanmış karar geri alınamaz, tutar değişmez.
        await AssertRejected(connection, $"DELETE FROM finance.staff_payouts WHERE id = '{payrollPayout.Id}'");
        await AssertRejected(connection, $"UPDATE finance.staff_payouts SET status = 'Pending', method = NULL, shift_id = NULL, resolved_at = NULL WHERE id = '{payrollPayout.Id}'");
        await AssertRejected(connection, $"UPDATE finance.staff_payouts SET amount = 1 WHERE id = '{advancePayout.Id}'");
        Assert.Equal(2L, await Count(connection, $"SELECT count(*) FROM finance.outbox_messages WHERE type LIKE '%StaffPayoutChangedV1%' AND payload::text LIKE '%{payrollPayout.Id}%'"));
    }

    [Fact]
    public async Task Parallel_cash_applies_write_the_drawer_movement_once_and_a_stray_StaffPayout_transaction_is_rejected_by_the_database()
    {
        var run = Guid.NewGuid();
        var audit = new AuditContext(UserId.New(), "IK-1", ReasonCode.Of("HR"), Guid.NewGuid());
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var payroll = new PayrollPaidV1(Guid.NewGuid(), audit.CorrelationId, DateTimeOffset.UtcNow, ApiFactory.Tenant, audit, run, 2026, 10, [new PayrollTotalDto("TRY", 1, 900m, 0, 0, 0, 0, 0, 0, 0, 900m)]);
            await scope.ServiceProvider.GetServices<IIntegrationEventHandler<PayrollPaidV1>>().OfType<PayrollPaidConsumer>().Single().Handle(payroll, default);
        }

        var cashier = UserId.New();
        await api.AddUser(cashier);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), cashier, "cage.shift:open", "cage.summary:view", "cage.staff_payouts:view", "cage.staff_payouts:apply");
        var client = api.ClientFor(cashier);
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", "PAR-PC");
        var opened = await client.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 5_000m } }, reasonCode = "SHIFT_START" });
        var shift = (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var payout = Assert.Single((await client.GetFromJsonAsync<StaffPayoutPage>("/api/v1/staff-payouts?status=Pending"))!.Items, i => i.SourceId == run);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            client.PostAsJsonAsync($"/api/v1/staff-payouts/{payout.Id}/apply", new { method = "Cash", shiftId = shift, reasonCode = "HR_PAY" })));
        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.NoContent);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{payout.Id}' AND type = 'StaffPayout'"));
        var summary = (await client.GetFromJsonAsync<ShiftSummary>($"/api/v1/cage/shifts/{shift}"))!;
        Assert.Equal(4_100m, summary.Balances.Single(b => b.Instrument == "Cash" && b.Currency == "TRY").Expected);

        // Eşleşen "Uygulanmış nakit" ödeme kaydı olmadan StaffPayout türünde çekmece hareketi DB'de yazılamaz.
        await AssertRejected(connection, $"INSERT INTO finance.cage_transactions (id, tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at) SELECT gen_random_uuid(), tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at FROM finance.cage_transactions WHERE id = '{payout.Id}' AND type = 'StaffPayout'");
    }

    private static async Task<long> Count(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
