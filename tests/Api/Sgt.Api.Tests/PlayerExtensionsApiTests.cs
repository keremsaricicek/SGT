using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.Modules.CasinoPlayer.Application.Birthdays;
using Sgt.Modules.CasinoPlayer.Application.Documents;
using Sgt.Modules.CasinoPlayer.Application.Entry;
using Sgt.Modules.CasinoPlayer.Application.History;
using Sgt.Modules.CasinoPlayer.Application.Hosts;
using Sgt.Modules.CasinoPlayer.Application.Preferences;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Application.Restrictions;

namespace Sgt.Api.Tests;

/// <summary>Spec 020, 021, 023, 024, 026: geçmiş, host, belge ve kısıt uçları ile DB korumaları.</summary>
public sealed class PlayerExtensionsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly byte[] Pdf = [.. "%PDF-1.7 gizli-icerik-123"u8];

    [Fact]
    public async Task History_lists_changes_in_range_and_rejects_open_ended_or_long_ranges()
    {
        var desk = await Desk();
        var player = await Register(desk, "HIST-1");
        await desk.PostAsJsonAsync($"/api/v1/players/{player.PlayerId}/cards", new { cardNumber = "990011", reasonCode = "NEW_CARD" });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var ok = await desk.GetFromJsonAsync<PlayerHistoryPage>(
            $"/api/v1/players/{player.PlayerId}/history?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}");
        var tooLong = await desk.GetAsync(new Uri($"/api/v1/players/{player.PlayerId}/history?from={today.AddDays(-200):yyyy-MM-dd}&to={today:yyyy-MM-dd}", UriKind.Relative));

        Assert.Equal(["CardIssued", "Registered"], ok!.Items.Select(h => h.Kind).Order());
        Assert.All(ok!.Items, h => Assert.DoesNotContain("HIST", h.Detail, StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task History_rows_cannot_be_updated_or_deleted()
    {
        var desk = await Desk();
        await Register(desk, "HIST-2");

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var delete = new NpgsqlCommand("DELETE FROM casino_player.player_history", connection);
        await using var update = new NpgsqlCommand("UPDATE casino_player.player_history SET detail = 'x'", connection);

        await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
        await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task History_pages_with_cursor_without_gaps_or_duplicates()
    {
        var desk = await Desk();
        var player = await Register(desk, "HIST-3");
        for (var i = 0; i < 3; i++)
        {
            await desk.PostAsJsonAsync($"/api/v1/players/{player.PlayerId}/cards", new { cardNumber = $"88{i:0000}", reasonCode = "NEW_CARD" });
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var url = $"/api/v1/players/{player.PlayerId}/history?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}&limit=2";
        var ids = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await desk.GetFromJsonAsync<PlayerHistoryPage>(cursor is null ? url : $"{url}&cursor={cursor}");
            ids.AddRange(page!.Items.Select(h => h.Id));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        Assert.True(ids.Count >= 4); // Registered + 3 kart değişimi (en az)
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.True(pages >= 2);
        Assert.Equal(HttpStatusCode.BadRequest, (await desk.GetAsync(new Uri(url + "&cursor=bozuk", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task Player_schema_has_birthday_index_encrypted_notes_and_check_constraints()
    {
        var desk = await Desk();
        var player = await Register(desk, "SCH-1");
        await desk.PutAsJsonAsync($"/api/v1/players/{player.PlayerId}/preferences",
            new { smoking = "NoPreference", notes = "gizli-not-xyz", reasonCode = "HOST_NOTE" });

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var notes = new NpgsqlCommand($"SELECT pref_notes_cipher FROM casino_player.players WHERE id = '{player.PlayerId}'", connection);
        var stored = (string?)await notes.ExecuteScalarAsync();
        await using var index = new NpgsqlCommand("SELECT count(*) FROM pg_indexes WHERE schemaname = 'casino_player' AND indexname = 'ix_players_tenant_id_birth_month_birth_day'", connection);
        await using var badAge = new NpgsqlCommand("INSERT INTO casino_player.entry_settings (tenant_id, minimum_age, updated_at, updated_by) VALUES (gen_random_uuid(), 10, now(), gen_random_uuid())", connection);
        await using var badKind = new NpgsqlCommand("UPDATE casino_player.players SET birth_month = 13", connection);

        Assert.NotNull(stored);
        Assert.DoesNotContain("gizli-not", stored, StringComparison.Ordinal);
        Assert.Equal(1L, await index.ExecuteScalarAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => badAge.ExecuteNonQueryAsync())).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => badKind.ExecuteNonQueryAsync())).SqlState);
    }

    [Fact]
    public async Task Host_can_be_assigned_listed_and_removed()
    {
        var desk = await Desk();
        var player = await Register(desk, "HOST-1");
        var host = Guid.NewGuid();

        var assign = await desk.PutAsJsonAsync($"/api/v1/players/{player.PlayerId}/host", new { hostUserId = host, reasonCode = "HOST_ASSIGN" });
        var again = await desk.PutAsJsonAsync($"/api/v1/players/{player.PlayerId}/host", new { hostUserId = host, reasonCode = "HOST_ASSIGN" });
        var list = await desk.GetFromJsonAsync<List<HostPlayerView>>($"/api/v1/players/hosts/{host}/players");
        var unassign = await desk.PutAsJsonAsync($"/api/v1/players/{player.PlayerId}/host", new { hostUserId = (Guid?)null, reasonCode = "HOST_ASSIGN" });

        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(player.PlayerId, Assert.Single(list!).PlayerId);
        Assert.Equal(HttpStatusCode.NoContent, unassign.StatusCode);
        Assert.Empty((await desk.GetFromJsonAsync<List<HostPlayerView>>($"/api/v1/players/hosts/{host}/players"))!);
    }

    [Fact]
    public async Task Player_host_read_and_birthday_list_carry_the_host_display_name()
    {
        var desk = await Desk();
        var staff = Guid.NewGuid();
        await desk.PostAsJsonAsync("/api/v1/identity/users", new { userId = staff, displayName = "Host Ayşe", employeeCode = $"H-{Guid.NewGuid():N}"[..10], reasonCode = "HIRE" });
        var day = new DateOnly(2026, 6, 21);
        var player = (await (await desk.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Host", lastName = "Okuma", birthDate = "1988-06-21", nationality = "TR", documentType = "Passport",
            documentNumber = $"HN-{Guid.NewGuid():N}", reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerRegistered>())!;

        var none = await desk.GetFromJsonAsync<PlayerHostView>($"/api/v1/players/{player.PlayerId}/host");
        await desk.PutAsJsonAsync($"/api/v1/players/{player.PlayerId}/host", new { hostUserId = staff, reasonCode = "HOST_ASSIGN" });
        var assigned = await desk.GetFromJsonAsync<PlayerHostView>($"/api/v1/players/{player.PlayerId}/host");
        var birthdays = await desk.GetFromJsonAsync<List<UpcomingBirthdayView>>($"/api/v1/players/birthdays?from={day:yyyy-MM-dd}&days=1");
        var unknown = await desk.GetAsync(new Uri($"/api/v1/players/{Guid.NewGuid()}/host", UriKind.Relative));

        Assert.Equal((null, null), (none!.HostUserId, none.HostName));
        Assert.Equal((staff, "Host Ayşe"), (assigned!.HostUserId, assigned.HostName));
        Assert.Equal("Host Ayşe", Assert.Single(birthdays!, b => b.PlayerId == player.PlayerId).HostName);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Location_is_empty_when_player_is_not_at_a_table_and_404_for_unknown_player()
    {
        var desk = await Desk();
        var player = await Register(desk, "LOC-1");

        var none = await desk.GetFromJsonAsync<List<PlayerLocationDto>>($"/api/v1/players/{player.PlayerId}/location");
        var missing = await desk.GetAsync(new Uri($"/api/v1/players/{Guid.NewGuid()}/location", UriKind.Relative));

        Assert.Empty(none!);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Document_round_trip_is_encrypted_at_rest_audited_and_cannot_be_deleted()
    {
        var desk = await Desk();
        var player = await Register(desk, "DOC-1");
        var url = $"/api/v1/players/{player.PlayerId}/documents";

        var upload = await desk.PostAsJsonAsync(url, new
        {
            kind = "Identity", fileName = "ahmet-pasaport.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String(Pdf), reasonCode = "KYC",
        });
        var id = (await upload.Content.ReadFromJsonAsync<Created>())!.Id;
        var list = await desk.GetFromJsonAsync<List<DocumentView>>(url);
        var download = await desk.GetAsync(new Uri($"{url}/{id}/content?reasonCode=KYC_CHECK", UriKind.Relative));
        var noReason = await desk.GetAsync(new Uri($"{url}/{id}/content", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal("ahmet-pasaport.pdf", Assert.Single(list!).FileName);
        Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var plain = new NpgsqlCommand("SELECT count(*) FROM casino_player.player_documents WHERE file_name_cipher LIKE '%pasaport%'", connection);
        Assert.Equal(0L, (long)(await plain.ExecuteScalarAsync())!);
        await using var views = new NpgsqlCommand($"SELECT count(*) FROM casino_player.player_history WHERE player_id = '{player.PlayerId}' AND kind = 'DocumentViewed'", connection);
        Assert.Equal(1L, (long)(await views.ExecuteScalarAsync())!);
        await using var delete = new NpgsqlCommand("DELETE FROM casino_player.player_documents", connection);
        await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());

        var archive = await desk.PostAsJsonAsync($"{url}/{id}/archive", new { reasonCode = "KYC_RENEW" });
        Assert.Equal(HttpStatusCode.NoContent, archive.StatusCode);
        Assert.Empty((await desk.GetFromJsonAsync<List<DocumentView>>(url))!);
        Assert.Equal(HttpStatusCode.NotFound, (await desk.GetAsync(new Uri($"{url}/{id}/content?reasonCode=X", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task Document_with_wrong_content_or_bad_base64_is_rejected()
    {
        var desk = await Desk();
        var player = await Register(desk, "DOC-2");
        var url = $"/api/v1/players/{player.PlayerId}/documents";

        var mismatch = await desk.PostAsJsonAsync(url, new { kind = "Identity", fileName = "a.png", contentType = "image/png", contentBase64 = Convert.ToBase64String(Pdf), reasonCode = "KYC" });
        var garbage = await desk.PostAsJsonAsync(url, new { kind = "Identity", fileName = "a.pdf", contentType = "application/pdf", contentBase64 = "***", reasonCode = "KYC" });

        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, garbage.StatusCode);
    }

    [Fact]
    public async Task Blacklist_warns_without_blocking_and_ban_blocks_card_issue()
    {
        var desk = await Desk();
        var listed = await Register(desk, "RES-1");
        var banned = await Register(desk, "RES-2");
        await desk.PostAsJsonAsync($"/api/v1/players/{listed.PlayerId}/restrictions", new { type = "Blacklisted", note = "şüpheli", reasonCode = "SECURITY" });
        var ban = await desk.PostAsJsonAsync($"/api/v1/players/{banned.PlayerId}/restrictions", new { type = "Banned", reasonCode = "SECURITY" });
        var duplicate = await desk.PostAsJsonAsync($"/api/v1/players/{banned.PlayerId}/restrictions", new { type = "Banned", reasonCode = "SECURITY" });

        var listedView = await desk.GetFromJsonAsync<PlayerView>($"/api/v1/players/{listed.PlayerId}");
        var cardForBanned = await desk.PostAsJsonAsync($"/api/v1/players/{banned.PlayerId}/cards", new { cardNumber = "991001", reasonCode = "NEW_CARD" });
        var history = await desk.GetFromJsonAsync<List<RestrictionHistoryView>>($"/api/v1/players/{banned.PlayerId}/restrictions");
        var onlyBanned = await desk.GetFromJsonAsync<List<ActiveRestrictionView>>("/api/v1/players/restrictions?type=Banned");

        Assert.Equal(HttpStatusCode.Created, ban.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.False(listedView!.IsRestricted);
        Assert.True(listedView.HasWarning);
        Assert.Equal(HttpStatusCode.Forbidden, cardForBanned.StatusCode);
        Assert.Single(history!);
        Assert.Contains(onlyBanned!, r => r.PlayerId == banned.PlayerId);
        Assert.DoesNotContain(onlyBanned!, r => r.PlayerId == listed.PlayerId);
    }

    [Fact]
    public async Task Restriction_rows_cannot_be_deleted()
    {
        var desk = await Desk();
        var player = await Register(desk, "RES-3");
        await desk.PostAsJsonAsync($"/api/v1/players/{player.PlayerId}/restrictions", new { type = "SelfExcluded", reasonCode = "PLAYER_REQUEST" });

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var delete = new NpgsqlCommand("DELETE FROM casino_player.player_restrictions", connection);
        await using var edit = new NpgsqlCommand("UPDATE casino_player.player_restrictions SET type = 'Banned'", connection);

        await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
        await Assert.ThrowsAsync<PostgresException>(() => edit.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Preferences_are_saved_and_read_back()
    {
        var desk = await Desk();
        var player = await Register(desk, "PREF-1");

        var save = await desk.PutAsJsonAsync($"/api/v1/players/{player.PlayerId}/preferences",
            new { drink = " Viski ", table = "BJ-2", dealer = (string?)null, smoking = "NonSmoker", notes = "sessiz", reasonCode = "HOST_NOTE" });
        var read = await desk.GetFromJsonAsync<PreferencesView>($"/api/v1/players/{player.PlayerId}/preferences");
        var tooLong = await desk.PutAsJsonAsync($"/api/v1/players/{player.PlayerId}/preferences",
            new { drink = new string('x', 101), smoking = "NoPreference", reasonCode = "HOST_NOTE" });

        Assert.Equal(HttpStatusCode.NoContent, save.StatusCode);
        Assert.Equal(new PreferencesView("Viski", "BJ-2", null, "NonSmoker", "sessiz"), read);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task Birthday_job_publishes_once_per_year_and_lists_upcoming()
    {
        var desk = await Desk();
        var day = new DateOnly(2026, 3, 14);
        var response = await desk.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Pasta", lastName = "Doğum", birthDate = "1991-03-14", nationality = "cy",
            documentType = "Passport", documentNumber = $"BD-{Guid.NewGuid():N}", reasonCode = "NEW_PLAYER",
        });
        var player = (await response.Content.ReadFromJsonAsync<PlayerRegistered>())!;

        var upcoming = await desk.GetFromJsonAsync<List<UpcomingBirthdayView>>($"/api/v1/players/birthdays?from={day:yyyy-MM-dd}&days=1");
        var first = await desk.PostAsJsonAsync("/api/v1/players/birthdays/publish", new { date = day, reasonCode = "DAILY_JOB" });
        var second = await desk.PostAsJsonAsync("/api/v1/players/birthdays/publish", new { date = day, reasonCode = "DAILY_JOB" });
        var future = await desk.PostAsJsonAsync("/api/v1/players/birthdays/publish", new { date = "2999-01-01", reasonCode = "DAILY_JOB" });
        var wide = await desk.GetAsync(new Uri($"/api/v1/players/birthdays?from={day:yyyy-MM-dd}&days=40", UriKind.Relative));

        Assert.Contains(upcoming!, b => b.PlayerId == player.PlayerId);
        Assert.Equal(1, (await first.Content.ReadFromJsonAsync<BirthdaysPublished>())!.Published);
        Assert.Equal(0, (await second.Content.ReadFromJsonAsync<BirthdaysPublished>())!.Published);
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wide.StatusCode);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var notices = new NpgsqlCommand($"SELECT count(*) FROM casino_player.birthday_notices WHERE player_id = '{player.PlayerId}'", connection);
        Assert.Equal(1L, (long)(await notices.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Entry_allows_adult_warns_blacklist_denies_ban_and_unknown_card_and_records_visit()
    {
        var desk = await Desk();
        var adult = await Register(desk, "ENT-1");
        var listed = await Register(desk, "ENT-2");
        var banned = await Register(desk, "ENT-3");
        var cards = new[] { ("66" + Random.Shared.Next(1000, 9999), adult), ("67" + Random.Shared.Next(1000, 9999), listed), ("68" + Random.Shared.Next(1000, 9999), banned) };
        foreach (var (card, player) in cards)
        {
            await desk.PostAsJsonAsync($"/api/v1/players/{player.PlayerId}/cards", new { cardNumber = card, reasonCode = "NEW_CARD" });
        }

        await desk.PostAsJsonAsync($"/api/v1/players/{listed.PlayerId}/restrictions", new { type = "Blacklisted", reasonCode = "SECURITY" });
        await desk.PostAsJsonAsync($"/api/v1/players/{banned.PlayerId}/restrictions", new { type = "Banned", reasonCode = "SECURITY" });

        var ok = await Check(desk, cards[0].Item1);
        var warn = await Check(desk, cards[1].Item1);
        var deny = await Check(desk, cards[2].Item1);
        var unknown = await Check(desk, "ZZ0000");

        Assert.Equal("Allowed", ok.Decision);
        Assert.Equal(("AllowedWithWarning", "Blacklisted"), (warn.Decision, Assert.Single(warn.Warnings)));
        Assert.Equal(("Denied", "Restricted"), (deny.Decision, deny.DenyReason));
        Assert.Equal(("Denied", "UnknownCard"), (unknown.Decision, unknown.DenyReason));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var history = await desk.GetFromJsonAsync<PlayerHistoryPage>($"/api/v1/players/{adult.PlayerId}/history?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}");
        Assert.Contains(history!.Items, h => h.Kind == "EntryAdmitted");
    }

    [Fact]
    public async Task Entry_reader_without_adapter_is_conflict_and_missing_card_is_bad_request()
    {
        var desk = await Desk();

        var reader = await desk.PostAsJsonAsync("/api/v1/players/entry/check", new { readFromDevice = true, reasonCode = "ENTRY" });
        var neither = await desk.PostAsJsonAsync("/api/v1/players/entry/check", new { readFromDevice = false, reasonCode = "ENTRY" });

        Assert.Equal(HttpStatusCode.Conflict, reader.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, neither.StatusCode);
    }

    [Fact]
    public async Task Entry_minimum_age_setting_is_validated_audited_and_read_back()
    {
        var desk = await Desk();

        var bad = await desk.PutAsJsonAsync("/api/v1/players/entry/settings", new { minimumAge = 12, reasonCode = "POLICY" });
        var ok = await desk.PutAsJsonAsync("/api/v1/players/entry/settings", new { minimumAge = 21, reasonCode = "POLICY" });
        var read = await desk.GetFromJsonAsync<EntrySettingsView>("/api/v1/players/entry/settings");

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Equal(21, read!.MinimumAge);
    }

    private static async Task<EntryResult> Check(HttpClient desk, string card) =>
        (await (await desk.PostAsJsonAsync("/api/v1/players/entry/check", new { cardNumber = card, readFromDevice = false, reasonCode = "ENTRY" })).Content.ReadFromJsonAsync<EntryResult>())!;

    private async Task<HttpClient> Desk()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var self = ApiFactory.SuperAdmin.Value;
        var role = await admin.PostAsJsonAsync("/api/v1/identity/roles", new { name = $"Oyuncu uzantıları {Guid.NewGuid():N}", reasonCode = "TEST" });
        var roleId = (await role.Content.ReadFromJsonAsync<Created>())!.Id;
        foreach (var p in new[]
        {
            "player.search:view", "player.profile:view", "player.profile:create", "player.profile:issue_card",
            "player.history:view", "player.locator:view", "player.host:view", "player.host:assign",
            "player.documents:view", "player.documents:upload", "player.documents:download", "player.documents:archive",
            "player.restrictions:view", "player.restrictions:add", "player.restrictions:remove",
            "player.preferences:view", "player.preferences:edit", "player.birthdays:view", "player.birthdays:publish",
            "player.entry:view", "player.entry:check", "player.entry:configure",
        })
        {
            await admin.PostAsJsonAsync($"/api/v1/identity/roles/{roleId}/permissions", new { permission = p, reasonCode = "TEST" });
        }

        await admin.PostAsJsonAsync($"/api/v1/identity/users/{self}/roles", new { roleId, reasonCode = "TEST" });
        return admin;
    }

    private static async Task<PlayerRegistered> Register(HttpClient desk, string document)
    {
        var response = await desk.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Deneme", lastName = "Oyuncu", birthDate = "1990-05-01", nationality = "cy",
            documentType = "Passport", documentNumber = $"{document}-{Guid.NewGuid():N}", phone = "+905330000009", reasonCode = "NEW_PLAYER",
        });
        return (await response.Content.ReadFromJsonAsync<PlayerRegistered>())!;
    }

    private sealed record Created(Guid Id);

    private sealed record PlayerLocationDto(string Kind, string Place, DateTimeOffset Since);
}
