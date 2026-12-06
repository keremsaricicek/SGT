using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.TableOps;

namespace Sgt.Api.Tests;

/// <summary>Spec 055-058: masa fill/credit, drop sayımı (oturum, giriş, fark, düzeltme), kapanış envanteri/win ve masa tanımı.</summary>
public sealed class TableOpsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Fill_credit_drop_correction_and_win_end_to_end()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "live.tables:define", "live.tables:edit", "live.tables:deactivate", "live.table_session:open", "live.table_session:close", "live.table_session:view");
        var code = $"T{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var table = (await (await admin.PostAsJsonAsync("/api/v1/floor/tables", new
        {
            code, gameType = "Blackjack", currency = "TRY", minBet = 100m, maxBet = 10_000m, houseEdgePercent = 2m, handsPerHour = 70, reasonCode = "SETUP",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;

        var (maker, checker) = await Users();
        var m = api.ClientFor(maker);
        var c = api.ClientFor(checker);

        // Kasa stoğu: ana kasaya chip ve nakit girer.
        var fundId = (await (await m.PostAsJsonAsync("/api/v1/vault/external-in", new
        {
            requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Chips", currency = "TRY", amount = 50_000m } }, note = "Stok", reasonCode = "VAULT_IN",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/vault/external/{fundId}/decision", new { approve = true, reasonCode = "VAULT_IN" })).StatusCode);

        // Kapalı masaya fill olmaz.
        var closedFill = await m.PostAsJsonAsync("/api/v1/table-ops/fills", Fill(Guid.NewGuid(), code, 1_000m));
        Assert.Equal(HttpStatusCode.Conflict, closedFill.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{table}/open", new { reasonCode = "OPEN", openingStock = 1_000m })).StatusCode);

        // Fill: istek, idempotency, dört göz, onay.
        var fillKey = Guid.NewGuid();
        var fill = await m.PostAsJsonAsync("/api/v1/table-ops/fills", Fill(fillKey, code.ToLowerInvariant(), 10_000m));
        var fillRepeat = await m.PostAsJsonAsync("/api/v1/table-ops/fills", Fill(fillKey, code, 10_000m));
        var fillMismatch = await m.PostAsJsonAsync("/api/v1/table-ops/fills", Fill(fillKey, code, 10_001m));
        var fillId = (await fill.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.Created, fill.StatusCode);
        Assert.Equal(fillId, (await fillRepeat.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, fillMismatch.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.PostAsJsonAsync($"/api/v1/table-ops/movements/{fillId}/decision", new { approve = true, reasonCode = "FILL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/table-ops/movements/{fillId}/decision", new { approve = true, reasonCode = "FILL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"/api/v1/table-ops/movements/{fillId}/decision", new { approve = true, reasonCode = "FILL" })).StatusCode);

        var stock = await m.GetFromJsonAsync<TableStockResult>("/api/v1/table-ops/stock", Json);
        Assert.Contains(stock!.Lines, l => l.TableCode == code && l.Instrument == "Chips" && l.Amount == 10_000m);

        // Credit: stoğu aşamaz; yetki ailesi yanlışsa bulunamaz.
        var over = await m.PostAsJsonAsync("/api/v1/table-ops/credits", Fill(Guid.NewGuid(), code, 10_000.01m));
        Assert.Equal(HttpStatusCode.Conflict, over.StatusCode);
        var credit = (await (await m.PostAsJsonAsync("/api/v1/table-ops/credits", Fill(Guid.NewGuid(), code, 4_000m))).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync($"/api/v1/table-ops/drops/{credit}/decision", new { approve = true, reasonCode = "CREDIT" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/table-ops/movements/{credit}/decision", new { approve = true, reasonCode = "CREDIT" })).StatusCode);
        stock = await m.GetFromJsonAsync<TableStockResult>("/api/v1/table-ops/stock", Json);
        Assert.Contains(stock!.Lines, l => l.TableCode == code && l.Amount == 6_000m);

        // Drop sayım oturumu, giriş, fark işareti, dört göz.
        var sessionKey = Guid.NewGuid();
        var session = await m.PostAsJsonAsync("/api/v1/table-ops/drop-sessions", new { requestId = sessionKey, reasonCode = "COUNT_START" });
        Assert.Equal(HttpStatusCode.Created, session.StatusCode);
        var sessionId = (await session.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        Assert.Equal(sessionId, (await (await m.PostAsJsonAsync("/api/v1/table-ops/drop-sessions", new { requestId = sessionKey, reasonCode = "COUNT_START" })).Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await m.PostAsJsonAsync("/api/v1/table-ops/drop-sessions", new { requestId = Guid.NewGuid(), reasonCode = "COUNT_START" })).StatusCode);

        var dropKey = Guid.NewGuid();
        var drop = await m.PostAsJsonAsync("/api/v1/table-ops/drops", Drop(dropKey, sessionId, code, 25_000m, 20_000m));
        var dropId = (await drop.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.Created, drop.StatusCode);
        Assert.Equal(dropId, (await (await m.PostAsJsonAsync("/api/v1/table-ops/drops", Drop(dropKey, sessionId, code, 25_000m, 20_000m))).Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await m.PostAsJsonAsync("/api/v1/table-ops/drops", Drop(Guid.NewGuid(), sessionId, code, 1m, 1m))).StatusCode); // aynı masa iki kez sayılmaz
        Assert.Equal(HttpStatusCode.Conflict, (await m.PostAsJsonAsync($"/api/v1/table-ops/drop-sessions/{sessionId}/close", new { reasonCode = "COUNT_END" })).StatusCode); // bekleyen giriş var
        Assert.Equal(HttpStatusCode.Forbidden, (await m.PostAsJsonAsync($"/api/v1/table-ops/drops/{dropId}/decision", new { approve = true, reasonCode = "COUNT_OK" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/table-ops/drops/{dropId}/decision", new { approve = true, reasonCode = "COUNT_OK" })).StatusCode);

        var drops = await m.GetFromJsonAsync<TableOperationPage>($"/api/v1/table-ops/drops?sessionId={sessionId}", Json);
        var entry = Assert.Single(drops!.Items);
        Assert.True(entry.VarianceFlagged);
        Assert.Equal(5_000m, Assert.Single(entry.CountResults).Variance);
        var sessions = await m.GetFromJsonAsync<DropSessionPage>("/api/v1/table-ops/drop-sessions", Json);
        var total = Assert.Single(sessions!.Items.Single(s => s.Id == sessionId).Totals);
        Assert.Equal((20_000m, 25_000m, 1), (total.Expected, total.Counted, total.Flagged));

        // Düzeltme: tek seferlik ters kayıt, dört göz; sonra yeniden sayım.
        var correction = await m.PostAsJsonAsync($"/api/v1/table-ops/drops/{dropId}/corrections", new { requestId = Guid.NewGuid(), note = "Yanlış sayım", reasonCode = "COUNT_FIX" });
        var correctionId = (await correction.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.Created, correction.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await m.PostAsJsonAsync($"/api/v1/table-ops/drops/{dropId}/corrections", new { requestId = Guid.NewGuid(), note = "Yine", reasonCode = "COUNT_FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.PostAsJsonAsync($"/api/v1/table-ops/drops/{correctionId}/decision", new { approve = true, reasonCode = "COUNT_FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/table-ops/drops/{correctionId}/decision", new { approve = true, reasonCode = "COUNT_FIX" })).StatusCode);
        var recount = await m.PostAsJsonAsync("/api/v1/table-ops/drops", Drop(Guid.NewGuid(), sessionId, code, 21_000m, 20_000m));
        var recountId = (await recount.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await c.PostAsJsonAsync($"/api/v1/table-ops/drops/{recountId}/decision", new { approve = true, reasonCode = "COUNT_OK" });
        Assert.Equal(HttpStatusCode.NoContent, (await m.PostAsJsonAsync($"/api/v1/table-ops/drop-sessions/{sessionId}/close", new { reasonCode = "COUNT_END" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await m.PostAsJsonAsync("/api/v1/table-ops/drops", Drop(Guid.NewGuid(), sessionId, code, 1m, 1m))).StatusCode); // kapalı oturum

        // Masa kapanış envanteri ve win: 3000 + 4000 + 21000 - 1000 - 10000 = 17000.
        var from = DateTimeOffset.UtcNow.AddHours(-1);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{table}/close", new { reasonCode = "CLOSE", closingStock = 3_000m })).StatusCode);
        var win = await admin.GetFromJsonAsync<List<TableWin>>($"/api/v1/floor/table-win?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"))}", Json);
        var row = Assert.Single(win!, w => w.TableCode == code);
        Assert.Equal((1_000m, 3_000m, 10_000m, 4_000m, 21_000m, 4_000m + 21_000m + 3_000m - 1_000m - 10_000m), (row.OpeningStock, row.ClosingStock, row.Fills, row.Credits, row.Drop, row.Win));

        // Veritabanı güvenceleri: append-only, oturum silinemez.
        await using var db = new NpgsqlConnection(api.ConnectionString);
        await db.OpenAsync();
        await AssertRejected(db, $"UPDATE finance.vault_ledger_entries SET amount = amount WHERE operation_id = '{fillId}'");
        await AssertRejected(db, $"DELETE FROM finance.vault_ledger_entries WHERE operation_id = '{fillId}'");
        await AssertRejected(db, $"DELETE FROM finance.drop_count_sessions WHERE id = '{sessionId}'");
        await AssertRejected(db, $"UPDATE finance.drop_count_sessions SET status = 'Open', closed_at = NULL, closed_by = NULL WHERE id = '{sessionId}'");
        await AssertRejected(db, $"UPDATE finance.vault_operations SET table_code = 'ZZ' WHERE id = '{fillId}'");
    }

    [Fact]
    public async Task Concurrent_same_key_requests_create_one_fill_and_parallel_credits_cannot_overdraw_the_table()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "live.tables:define", "live.table_session:open");
        var code = $"P{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var table = (await (await admin.PostAsJsonAsync("/api/v1/floor/tables", new
        {
            code, gameType = "Roulette", currency = "TRY", minBet = 10m, maxBet = 1_000m, houseEdgePercent = 2.7m, handsPerHour = 40, reasonCode = "SETUP",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await admin.PostAsJsonAsync($"/api/v1/floor/tables/{table}/open", new { reasonCode = "OPEN" });
        var (maker, checker) = await Users();
        var m = api.ClientFor(maker);
        var c = api.ClientFor(checker);
        var fundId = (await (await m.PostAsJsonAsync("/api/v1/vault/external-in", new
        {
            requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Chips", currency = "TRY", amount = 10_000m } }, note = "Stok", reasonCode = "VAULT_IN",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await c.PostAsJsonAsync($"/api/v1/vault/external/{fundId}/decision", new { approve = true, reasonCode = "VAULT_IN" });

        var key = Guid.NewGuid();
        var same = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => m.PostAsJsonAsync("/api/v1/table-ops/fills", Fill(key, code, 1_000m))));
        var ids = new HashSet<Guid>();
        foreach (var r in same.Where(r => r.StatusCode == HttpStatusCode.Created))
        {
            ids.Add((await r.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        }

        Assert.Single(ids);
        await c.PostAsJsonAsync($"/api/v1/table-ops/movements/{ids.Single()}/decision", new { approve = true, reasonCode = "FILL" });

        // Stok 1000: iki ayrı 800'lük credit isteği ikisi de istek anında geçer, yalnız biri onaylanabilir.
        var a = (await (await m.PostAsJsonAsync("/api/v1/table-ops/credits", Fill(Guid.NewGuid(), code, 800m))).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var b = (await (await m.PostAsJsonAsync("/api/v1/table-ops/credits", Fill(Guid.NewGuid(), code, 800m))).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var decisions = await Task.WhenAll(
            c.PostAsJsonAsync($"/api/v1/table-ops/movements/{a}/decision", new { approve = true, reasonCode = "CREDIT" }),
            c.PostAsJsonAsync($"/api/v1/table-ops/movements/{b}/decision", new { approve = true, reasonCode = "CREDIT" }));
        var detail = string.Join(" | ", await Task.WhenAll(decisions.Select(async d => $"{(int)d.StatusCode} {await d.Content.ReadAsStringAsync()}")));
        Assert.True(decisions.Count(d => d.StatusCode == HttpStatusCode.NoContent) == 1, detail);
        Assert.True(decisions.Count(d => d.StatusCode == HttpStatusCode.Conflict) == 1, detail);
        var stock = await m.GetFromJsonAsync<TableStockResult>("/api/v1/table-ops/stock", Json);
        Assert.Equal(200m, stock!.Lines.Single(l => l.TableCode == code).Amount);
    }

    [Fact]
    public async Task Table_definition_can_be_edited_deactivated_and_reactivated_but_not_while_open()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "live.tables:define", "live.tables:edit", "live.tables:deactivate", "live.tables:view", "live.table_session:open", "live.table_session:close");
        var code = $"E{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var id = (await (await admin.PostAsJsonAsync("/api/v1/floor/tables", new
        {
            code, gameType = "Poker", currency = "EUR", minBet = 5m, maxBet = 500m, houseEdgePercent = 5m, handsPerHour = 30, reasonCode = "SETUP",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;

        var bad = await admin.PutAsJsonAsync($"/api/v1/floor/tables/{id}", new { gameType = "Poker", minBet = 600m, maxBet = 500m, houseEdgePercent = 5m, handsPerHour = 30, reasonCode = "EDIT" });
        var edit = await admin.PutAsJsonAsync($"/api/v1/floor/tables/{id}", new { gameType = "Baccarat", minBet = 10m, maxBet = 800m, houseEdgePercent = 1.2m, handsPerHour = 60, reasonCode = "EDIT" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, edit.StatusCode);

        await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/open", new { reasonCode = "OPEN" });
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/deactivate", new { reasonCode = "OFF" })).StatusCode);
        await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/close", new { reasonCode = "CLOSE" });
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/deactivate", new { reasonCode = "OFF" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/deactivate", new { reasonCode = "OFF" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/open", new { reasonCode = "OPEN" })).StatusCode);

        var list = await admin.GetFromJsonAsync<List<TableRowDto>>("/api/v1/floor/tables", Json);
        var row = list!.Single(t => t.Code == code);
        Assert.False(row.IsActive);
        Assert.Equal((10m, 800m, "Baccarat"), (row.MinBet, row.MaxBet, row.GameType));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/activate", new { reasonCode = "ON" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/v1/floor/tables/{id}/open", new { reasonCode = "OPEN" })).StatusCode);
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static object Fill(Guid key, string code, decimal amount) => new
    {
        requestId = key, tableCode = code, lines = new[] { new { instrument = "Chips", currency = "TRY", amount } }, note = "Masa hareketi", reasonCode = "TABLE_CHIPS",
    };

    private static object Drop(Guid key, Guid sessionId, string code, decimal counted, decimal expected) => new
    {
        requestId = key, sessionId, tableCode = code, counted = new[] { new { instrument = "Cash", currency = "TRY", amount = counted } },
        expected = new[] { new { instrument = "Cash", currency = "TRY", amount = expected } }, note = "Sayım", reasonCode = "COUNT",
    };

    private async Task<(UserId Maker, UserId Checker)> Users()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var maker = UserId.New();
        var checker = UserId.New();
        await api.AddUser(maker);
        await api.AddUser(checker);
        await TestRoles.GrantTo(admin, maker, "vault.external:request", "vault.stock:view", "live.chips:request", "live.chips:view", "live.drop:session", "live.drop:enter", "live.drop:correct", "live.drop:view");
        await TestRoles.GrantTo(admin, checker, "vault.external:approve", "vault.stock:view", "live.chips:approve", "live.drop:approve", "live.drop:view");
        return (maker, checker);
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }

    private sealed record IdResponse(Guid Id);

    private sealed record TableWin(string TableCode, decimal OpeningStock, decimal? ClosingStock, decimal Fills, decimal Credits, decimal Drop, decimal? Win);

    private sealed record TableRowDto(string Code, string GameType, decimal MinBet, decimal MaxBet, bool IsActive);
}
