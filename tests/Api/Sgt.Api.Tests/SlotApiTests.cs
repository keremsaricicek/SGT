using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Audit.Application.Search;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Api.Tests;

public sealed class SlotApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] AllPermissions =
    [
        "slot.inventory:define", "slot.meters:enter", "slot.meters:ingest", "slot.meters:import", "slot.meters:adjust", "slot.performance:view",
        "slot.maintenance:open", "slot.maintenance:close", "slot.alerts:acknowledge", "slot.alerts:view", "slot.maintenance:view",
        "slot.machine:view", "slot.machines_setup:define", "slot.inventory:request_correction",
    ];

    [Fact]
    public async Task OpenApi_adjustment_schema_matches_slot_request_body()
    {
        var json = await api.CreateClient().GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative));
        var doc = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        var schemaRef = doc["paths"]!["/api/v1/slot/adjustments"]!["post"]!["requestBody"]!["content"]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>();
        var schema = doc["components"]!["schemas"]![schemaRef.Split('/')[^1]]!["properties"]!.AsObject();
        Assert.True(schema.ContainsKey("assetNumber"), "Slot düzeltme şeması sunucu gövdesiyle uyuşmuyor (şema adı çakışması).");
        Assert.True(schema.ContainsKey("businessDate"));
    }

    private static string Asset() => $"T-{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private async Task<HttpClient> Operator()
    {
        var client = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(client, AllPermissions);
        return client;
    }

    private static Task<HttpResponseMessage> Define(HttpClient c, string asset, decimal hold = 10m) =>
        c.PostAsJsonAsync("/api/v1/slot/machines", new
        {
            assetNumber = asset, location = "Salon A", brand = "Demo", model = "M1", denomination = 0.05m, currency = "TRY",
            theoreticalHoldPercent = hold, reasonCode = "SETUP",
        });

    private static Task<HttpResponseMessage> Read(HttpClient c, string asset, DateTimeOffset at, decimal coinIn, decimal coinOut, string reference, string path = "/api/v1/slot/readings", bool reset = false) =>
        c.PostAsJsonAsync(path, new
        {
            assetNumber = asset, readAt = at, coinIn, coinOut, jackpot = 0m, gamesPlayed = 10L, drop = 0m, reference, isReset = reset,
            note = reset ? "RAM clear" : null, reasonCode = "METERS",
        });

    [Fact]
    public async Task Machine_readings_flow_idempotency_alert_adjustment_performance_and_audit()
    {
        var c = await Operator();
        var asset = Asset();
        var correlation = Guid.NewGuid();
        c.DefaultRequestHeaders.Add("X-Correlation-Id", correlation.ToString());
        var day = new DateOnly(2026, 12, 1);
        var at = BusinessDay.For(day).Start.AddHours(12);

        var created = await Define(c, asset);
        var duplicate = await Define(c, asset);
        var first = await Read(c, asset, at, 1_000m, 900m, $"{asset}-1");
        var repeat = await Read(c, asset, at, 1_000m, 900m, $"{asset}-1");
        var mismatch = await Read(c, asset, at, 5_000m, 900m, $"{asset}-1");
        var second = await Read(c, asset, at.AddHours(1), 2_000m, 1_800m, $"{asset}-2", "/api/v1/slot/readings/device");
        var backwards = await Read(c, asset, at.AddHours(2), 1_500m, 1_800m, $"{asset}-3");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeat.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, backwards.StatusCode);

        var machineId = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var detail = (await c.GetFromJsonAsync<MachineDetailResponse>($"/api/v1/slot/machines/{machineId}"))!;
        Assert.Equal(2, detail.Readings.Count);

        var alerts = (await c.GetFromJsonAsync<List<AlertResponse>>("/api/v1/slot/alerts?openOnly=true"))!;
        var alert = Assert.Single(alerts, a => a.MachineId == machineId);
        Assert.Contains("coin_in", alert.Detail, StringComparison.Ordinal);
        var ack = await c.PostAsJsonAsync($"/api/v1/slot/alerts/{alert.AlertId}/acknowledge", new { reasonCode = "SEEN" });
        Assert.Equal(HttpStatusCode.NoContent, ack.StatusCode);
        Assert.DoesNotContain((await c.GetFromJsonAsync<List<AlertResponse>>("/api/v1/slot/alerts?openOnly=true"))!, a => a.AlertId == alert.AlertId);

        var adjust = new { assetNumber = asset, businessDate = day, coinIn = -100m, coinOut = 0m, jackpot = 0m, gamesPlayed = 0L, note = "yanlış okuma", reference = $"{asset}-adj", reasonCode = "FIX" };
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/v1/slot/adjustments", adjust)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/v1/slot/adjustments", adjust)).StatusCode);

        var report = (await c.GetFromJsonAsync<PerformanceResponse>($"/api/v1/slot/performance?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&machineId={machineId}"))!;
        var row = Assert.Single(report.Rows);
        Assert.Equal(1_900m, row.CoinIn);
        Assert.Equal(1_800m, row.CoinOut);
        Assert.Equal(100m, row.Win);
        Assert.Equal(5.26m, row.HoldPercent);
        Assert.Equal(190m, row.TheoreticalWin);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/slot/performance?from={day:yyyy-MM-dd}&to={day.AddDays(40):yyyy-MM-dd}")).StatusCode);

        var entries = (await Eventually.Until(
            () => c.GetFromJsonAsync<List<AuditEntryView>>($"/api/v1/audit/entries?correlationId={correlation}")!,
            list => list!.Count(e => e.EventType == typeof(SlotChangedV1).FullName) >= 4))!;
        Assert.True(entries.Count(e => e.EventType == typeof(SlotChangedV1).FullName) >= 4);
    }

    [Fact]
    public async Task Csv_import_and_incident_lifecycle()
    {
        var c = await Operator();
        var asset = Asset();
        var created = await Define(c, asset);
        var machineId = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var csv = $"asset_number,read_at,coin_in,coin_out,jackpot,games_played,drop\n{asset},2026-12-01T08:00:00Z,100.00,80.00,0,10,40\n{asset},2026-12-01T09:00:00Z,50.00,80.00,0,10,40\n";

        var import = await c.PostAsJsonAsync("/api/v1/slot/readings/import", new { csv, reasonCode = "IMPORT" });
        var report = (await import.Content.ReadFromJsonAsync<ImportResponse>())!;

        Assert.Equal(1, report.Imported);
        Assert.Equal("Slot.MeterWentBackwards", Assert.Single(report.Errors).Code);

        var open = await c.PostAsJsonAsync("/api/v1/slot/incidents", new { assetNumber = asset, kind = "Fault", description = "Ekran açılmıyor", reference = $"{asset}-inc", reasonCode = "FAULT" });
        var incidentId = (await open.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var openAgain = await c.PostAsJsonAsync("/api/v1/slot/incidents", new { assetNumber = asset, kind = "Fault", description = "Ekran açılmıyor", reference = $"{asset}-inc", reasonCode = "FAULT" });
        var close = await c.PostAsJsonAsync($"/api/v1/slot/incidents/{incidentId}/close", new { resolution = "Kart değişti", reasonCode = "FIXED" });
        var closeAgain = await c.PostAsJsonAsync($"/api/v1/slot/incidents/{incidentId}/close", new { resolution = "tekrar", reasonCode = "FIXED" });

        Assert.Equal(HttpStatusCode.Created, open.StatusCode);
        Assert.Equal(incidentId, (await openAgain.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.NoContent, close.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, closeAgain.StatusCode);
        var list = (await c.GetFromJsonAsync<List<IncidentResponse>>($"/api/v1/slot/incidents?machineId={machineId}&openOnly=false"))!;
        Assert.NotNull(Assert.Single(list).ClosedAt);
    }

    [Fact]
    public async Task Readings_and_adjustments_are_append_only_in_the_database()
    {
        var c = await Operator();
        var asset = Asset();
        await Define(c, asset);
        await Read(c, asset, DateTimeOffset.UtcNow.AddDays(-1), 100m, 90m, $"{asset}-1");
        await c.PostAsJsonAsync("/api/v1/slot/adjustments", new { assetNumber = asset, businessDate = new DateOnly(2026, 12, 1), coinIn = 5m, coinOut = 0m, jackpot = 0m, gamesPlayed = 0L, note = "n", reference = $"{asset}-a", reasonCode = "FIX" });

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        foreach (var sql in new[]
        {
            "UPDATE slot.meter_readings SET coin_in = 0", "DELETE FROM slot.meter_readings",
            "UPDATE slot.meter_adjustments SET delta_coin_in = 0", "DELETE FROM slot.meter_adjustments",
        })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Contains("append-only", error.MessageText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Parallel_requests_with_the_same_reference_create_one_reading_and_one_event()
    {
        var c = await Operator();
        var asset = Asset();
        var created = await Define(c, asset);
        var machineId = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var at = DateTimeOffset.UtcNow.AddHours(-3);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Read(c, asset, at, 100m, 90m, $"{asset}-same")));

        Assert.All(results, r => Assert.True(r.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(results, r => r.StatusCode == HttpStatusCode.NoContent);
        var detail = (await c.GetFromJsonAsync<MachineDetailResponse>($"/api/v1/slot/machines/{machineId}"))!;
        Assert.Single(detail.Readings);
    }

    [Fact]
    public async Task Endpoints_need_their_permissions()
    {
        var nobody = new UserId(Guid.NewGuid());
        await api.AddUser(nobody);
        var c = api.ClientFor(nobody);

        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/slot/machines")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Define(c, Asset())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Read(c, Asset(), DateTimeOffset.UtcNow, 1m, 0m, "x")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Read(c, Asset(), DateTimeOffset.UtcNow, 1m, 0m, "x", "/api/v1/slot/readings/device")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/slot/performance?from=2026-12-01&to=2026-12-02")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/slot/alerts")).StatusCode);
    }

    [Fact]
    public async Task S_Slot_reading_reaches_S_Plus_through_the_single_SlotMetersReportedV1_contract()
    {
        var c = await Operator();
        var asset = Asset();
        await Define(c, asset);
        var floor = await c.PostAsJsonAsync("/api/v1/floor/slots", new
        {
            assetNumber = asset, area = "Salon A", manufacturer = "Demo", model = "M1", denomination = 0.05m, currency = "TRY", reasonCode = "SETUP",
        });
        var floorId = (await floor.Content.ReadFromJsonAsync<IdResponse>())!.Id;

        await Read(c, asset, DateTimeOffset.UtcNow.AddHours(-2), 500m, 400m, $"{asset}-1");

        var plusView = await Eventually.Until(
            () => c.GetFromJsonAsync<PlusMachineResponse>($"/api/v1/floor/slots/{floorId}")!,
            v => v!.Readings.Count == 1);
        var reading = Assert.Single(plusView!.Readings);
        Assert.Equal("SSlot", reading.Source);
        Assert.Equal(500m, reading.Meters.CoinIn);
    }

    [Fact]
    public async Task Future_dated_reading_is_rejected_and_state_correction_needs_a_second_user()
    {
        var c = await Operator();
        var asset = Asset();
        var machineId = (await (await Define(c, asset)).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var good = DateTimeOffset.UtcNow.AddHours(-2);
        await Read(c, asset, good, 100m, 90m, $"{asset}-1");

        var future = await Read(c, asset, DateTimeOffset.UtcNow.AddYears(5), 200m, 150m, $"{asset}-future");
        var old = await Read(c, asset, DateTimeOffset.UtcNow.AddDays(-400), 1m, 0m, $"{asset}-old");
        var next = await Read(c, asset, DateTimeOffset.UtcNow.AddHours(-1), 150m, 120m, $"{asset}-2");

        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, next.StatusCode);

        object Body(string reference, bool supersedes) => new
        {
            assetNumber = asset, newLastReadAt = good, coinIn = 100m, coinOut = 90m, jackpot = 0m, gamesPlayed = 10L, note = "ikinci okuma hatalı",
            reference, supersedesReadings = supersedes, reasonCode = "FIX",
        };
        var rollbackWithoutAck = await c.PostAsJsonAsync("/api/v1/slot/state-corrections", Body($"{asset}-corr0", false));
        Assert.Equal(HttpStatusCode.Conflict, rollbackWithoutAck.StatusCode);
        var request = await c.PostAsJsonAsync("/api/v1/slot/state-corrections", Body($"{asset}-corr", true));
        var correctionId = (await request.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var pending = (await c.GetFromJsonAsync<List<CorrectionResponse>>("/api/v1/slot/state-corrections"))!.Single(x => x.CorrectionId == correctionId);
        Assert.False(pending.IsStale);
        Assert.Equal(asset, pending.AssetNumber);
        Assert.NotNull(pending.CurrentLastReadAt);
        var self = await c.PostAsJsonAsync($"/api/v1/slot/state-corrections/{correctionId}/decide", new { approve = true, reasonCode = "FIX" });
        Assert.Equal(HttpStatusCode.Created, request.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);

        var checker = new UserId(Guid.NewGuid());
        await api.AddUser(checker);
        await TestRoles.GrantTo(c, checker, "slot.inventory:approve_correction");
        var approver = api.ClientFor(checker);
        var approved = await approver.PostAsJsonAsync($"/api/v1/slot/state-corrections/{correctionId}/decide", new { approve = true, reasonCode = "FIX" });
        var again = await approver.PostAsJsonAsync($"/api/v1/slot/state-corrections/{correctionId}/decide", new { approve = true, reasonCode = "FIX" });

        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.DoesNotContain((await c.GetFromJsonAsync<List<CorrectionResponse>>("/api/v1/slot/state-corrections"))!, x => x.CorrectionId == correctionId);
        var summary = (await c.GetFromJsonAsync<MachineDetailResponse>($"/api/v1/slot/machines/{machineId}"))!;
        Assert.Equal(good.UtcDateTime, summary.Machine.LastReadAt!.Value.UtcDateTime, TimeSpan.FromMilliseconds(1));
    }

    private sealed record CorrectionResponse(Guid CorrectionId, string AssetNumber, DateTimeOffset? CurrentLastReadAt, bool IsStale);

    private sealed record MachineSummaryResponse(DateTimeOffset? LastReadAt);

    private sealed record IdResponse(Guid Id);

    private sealed record ReadingResponse(DateTimeOffset ReadAt, string Method);

    private sealed record MachineDetailResponse(MachineSummaryResponse Machine, List<ReadingResponse> Readings);

    private sealed record AlertResponse(Guid AlertId, Guid MachineId, string Kind, string Detail);

    private sealed record IncidentResponse(Guid IncidentId, DateTimeOffset? ClosedAt);

    private sealed record ImportError(string Code);

    private sealed record ImportResponse(int Imported, List<ImportError> Errors);

    private sealed record PerformanceRow(decimal CoinIn, decimal CoinOut, decimal Win, decimal HoldPercent, decimal TheoreticalWin);

    private sealed record PerformanceResponse(List<PerformanceRow> Rows);

    private sealed record PlusMeters(decimal CoinIn);

    private sealed record PlusReading(string Source, PlusMeters Meters);

    private sealed record PlusMachineResponse(List<PlusReading> Readings);
}
