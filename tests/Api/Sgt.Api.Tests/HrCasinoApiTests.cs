using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Casino;
using Sgt.Modules.HumanResources.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Spec 040: oyun yasağı, kara liste, aday takibi, geçmiş kontrolü, performans ve disiplin; gerçek PostgreSQL, sentetik veri.</summary>
public sealed class HrCasinoApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] Adder =
    [
        .. HrApi.Staff, "hr.gaming_ban:add", "hr.blacklist:add", "hr.background_checks:record", "hr.performance:record", "hr.discipline:record", "hr.recruitment:manage", "hr.recruitment:hire",
    ];

    private static readonly int[] ExpectedSeq = [1, 2, 3, 4];

    private static readonly string[] Remover = ["hr.gaming_ban:remove", "hr.blacklist:remove"];

    private async Task<Guid> RegisterPlayer()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "player.profile:create");
        var response = await admin.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Oyun", lastName = "Personel", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"H{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("playerId").GetGuid();
    }

    private async Task<bool> IsBanned(Guid player)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IStaffGamingBanQuery>().IsBanned(ApiFactory.Tenant, player, default);
    }

    [Fact]
    public async Task Gaming_ban_blocks_the_linked_player_needs_a_second_person_to_lift_and_pins_the_link()
    {
        var adder = await HrApi.UserWith(api, Adder);
        var remover = await HrApi.UserWith(api, Remover);
        var (employee, _, _) = await HrApi.Hire(adder);
        var (other, _, _) = await HrApi.Hire(adder);
        var player = await RegisterPlayer();
        object Link(Guid? p) => new { playerId = p, reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.NotFound, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/link-player", Link(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/link-player", Link(player))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/link-player", Link(player))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{other}/link-player", Link(player))).StatusCode);
        Assert.False(await IsBanned(player));

        var banId = Guid.NewGuid();
        object Ban(Guid id, string reason = "Personel oyun yasağı") => new { requestId = id, reason, reasonCode = "HR" };
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/gaming-ban", Ban(Guid.NewGuid(), "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/gaming-ban", Ban(banId))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/gaming-ban", Ban(banId))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/gaming-ban", Ban(banId, "Başka gerekçe"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/gaming-ban", Ban(Guid.NewGuid()))).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.staff_gaming_bans WHERE employee_id = '{employee}'"));
        Assert.True(await IsBanned(player));
        Assert.False(await IsBanned(Guid.NewGuid()));

        // Yasak dört göz kaldırma akışı olmadan atlatılamaz: bağ çözülemez/değiştirilemez.
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/link-player", Link(null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/link-player", Link(await RegisterPlayer()))).StatusCode);
        Assert.True(await IsBanned(player));

        // Bağsız personele yasak varken sonradan bağlanan oyuncuya yasak uygulanır ve olay yayımlanır.
        var banOther = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{other}/gaming-ban", Ban(banOther))).StatusCode);
        var otherPlayer = await RegisterPlayer();
        Assert.Equal(HttpStatusCode.NoContent, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{other}/link-player", Link(otherPlayer))).StatusCode);
        Assert.True(await IsBanned(otherPlayer));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.outbox_messages WHERE type LIKE '%StaffGamingBanChangedV1%' AND payload::text LIKE '%{otherPlayer}%'"));

        // Dört göz: ekleyen kaldıramaz; yarışan kaldırmalardan biri geçer.
        Assert.Equal(HttpStatusCode.Forbidden, (await adder.PostAsJsonAsync($"/api/v1/hr/gaming-bans/{banId}/remove", new { reasonCode = "HR" })).StatusCode);
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => remover.PostAsJsonAsync($"/api/v1/hr/gaming-bans/{banId}/remove", new { reasonCode = "HR" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.False(await IsBanned(player));
        Assert.Equal(HttpStatusCode.NoContent, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/link-player", Link(null))).StatusCode);

        var active = (await adder.GetFromJsonAsync<Page<GamingBanView>>("/api/v1/hr/gaming-bans?active=true"))!;
        Assert.DoesNotContain(active.Items, b => b.Id == banId);
        Assert.Equal(HttpStatusCode.NotFound, (await remover.PostAsJsonAsync($"/api/v1/hr/gaming-bans/{Guid.NewGuid()}/remove", new { reasonCode = "HR" })).StatusCode);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.staff_gaming_bans SET reason = 'değişti' WHERE id = '{banId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.staff_gaming_bans WHERE id = '{banId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.staff_gaming_bans SET removed_by = actor_id, removed_at = now() WHERE id = '{banOther}'"));
    }

    [Fact]
    public async Task Blacklisted_identity_cannot_be_hired_directly_or_from_a_candidate_until_lifted_by_a_second_person()
    {
        var adder = await HrApi.UserWith(api, Adder);
        var remover = await HrApi.UserWith(api, Remover);
        var doc = HrApi.Doc();
        var entry = Guid.NewGuid();
        object Body(Guid id, string number) => new { requestId = id, documentType = "NationalId", documentNumber = number, firstName = "Kara", lastName = "Liste", reason = "Güvenlik ihlali", reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/blacklist", Body(entry, doc))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/blacklist", Body(entry, doc))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/blacklist", Body(entry, doc + "9"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/blacklist", Body(Guid.NewGuid(), doc.ToLowerInvariant()))).StatusCode);
        var stored = (string)(await HrApi.Scalar(api, $"SELECT document_encrypted || document_blind_index FROM hr.staff_blacklist WHERE id = '{entry}'"))!;
        Assert.DoesNotContain(doc, stored, StringComparison.OrdinalIgnoreCase);
        var listed = (await adder.GetFromJsonAsync<Page<BlacklistView>>("/api/v1/hr/blacklist?active=true"))!;
        Assert.Equal($"****{doc[^4..]}", listed.Items.Single(b => b.Id == entry).MaskedDocumentNumber);

        object Hire(Guid id) => new
        {
            requestId = id, firstName = "Deniz", lastName = "Örnek", birthDate = "1990-05-17", nationality = "TR", documentType = "NationalId", documentNumber = doc, phone = (string?)null,
            hireDate = "2026-01-01", contract = HrApi.Contract(), reasonCode = "HR",
        };
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/employees", Hire(Guid.NewGuid()))).StatusCode);

        var candidate = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/recruitment/candidates", new { requestId = candidate, firstName = "Kara", lastName = "Aday", contact = "kara@example.test", position = "Krupiye", reasonCode = "HR" })).StatusCode);
        foreach (var stage in new[] { "Interview", "Offer" })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{candidate}/stage", new { stage, reasonCode = "HR" })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{candidate}/hire", Hire(Guid.NewGuid()))).StatusCode);
        Assert.Equal("Offer", (await adder.GetFromJsonAsync<CandidateView>($"/api/v1/hr/recruitment/candidates/{candidate}"))!.Stage);

        Assert.Equal(HttpStatusCode.Forbidden, (await adder.PostAsJsonAsync($"/api/v1/hr/blacklist/{entry}/remove", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await remover.PostAsJsonAsync($"/api/v1/hr/blacklist/{entry}/remove", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await remover.PostAsJsonAsync($"/api/v1/hr/blacklist/{entry}/remove", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{candidate}/hire", Hire(Guid.NewGuid()))).StatusCode);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.staff_blacklist SET first_name = 'X' WHERE id = '{entry}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.staff_blacklist WHERE id = '{entry}'"));
    }

    [Fact]
    public async Task Candidate_pipeline_enforces_stages_hires_once_in_one_transaction_and_keeps_append_only_history()
    {
        var adder = await HrApi.UserWith(api, Adder);
        var manager = await HrApi.UserWith(api, ["hr.recruitment:manage"]);
        var id = Guid.NewGuid();
        object Add(string contact = "ece@example.test") => new { requestId = id, firstName = "Ece", lastName = "Aday", contact, position = "Krupiye", reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync("/api/v1/hr/recruitment/candidates", new { requestId = Guid.NewGuid(), firstName = "", lastName = "A", position = "K", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/recruitment/candidates", Add())).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/recruitment/candidates", Add())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/recruitment/candidates", Add("baska@example.test"))).StatusCode);
        Assert.DoesNotContain("ece@example.test", (string)(await HrApi.Scalar(api, $"SELECT contact_encrypted FROM hr.candidates WHERE id = '{id}'"))!, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/stage", new { stage = "Offer", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/stage", new { stage = "Hired", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/stage", new { stage = "Nope", reasonCode = "HR" })).StatusCode);
        var doc = HrApi.Doc();
        object Hire(Guid employeeId) => new
        {
            requestId = employeeId, firstName = "Ece", lastName = "Aday", birthDate = "1992-02-02", nationality = "TR", documentType = "NationalId", documentNumber = doc, phone = (string?)null,
            hireDate = "2026-02-01", contract = HrApi.Contract(), reasonCode = "HR",
        };
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/hire", Hire(Guid.NewGuid()))).StatusCode);
        Assert.Equal(0L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employees WHERE document_blind_index IS NOT NULL AND created_at > now() - interval '1 minute' AND hire_date = '2026-02-01' AND first_name = 'Ece'"));

        foreach (var stage in new[] { "Interview", "Offer" })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/stage", new { stage, reasonCode = "HR" })).StatusCode);
        }

        // İşe alım yalnız hire yetkisiyle.
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/hire", Hire(Guid.NewGuid()))).StatusCode);
        var employeeId = Guid.NewGuid();
        var hired = await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/hire", Hire(employeeId));
        Assert.Equal(HttpStatusCode.Created, hired.StatusCode);
        var number = (await hired.Content.ReadFromJsonAsync<HrApi.Hired>())!.EmployeeNumber;
        var replay = await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/hire", Hire(employeeId));
        Assert.Equal(number, (await replay.Content.ReadFromJsonAsync<HrApi.Hired>())!.EmployeeNumber);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/hire", Hire(Guid.NewGuid()))).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employees WHERE id = '{employeeId}'"));

        var view = (await adder.GetFromJsonAsync<CandidateView>($"/api/v1/hr/recruitment/candidates/{id}"))!;
        Assert.Equal(("Hired", employeeId), (view.Stage, view.HiredEmployeeId));
        Assert.Equal(ExpectedSeq, view.History.Select(h => h.Seq).ToArray());
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{id}/stage", new { stage = "Rejected", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adder.GetAsync($"/api/v1/hr/recruitment/candidates/{Guid.NewGuid()}")).StatusCode);
        Assert.Contains(id, (await adder.GetFromJsonAsync<Page<CandidateListItem>>("/api/v1/hr/recruitment/candidates?stage=Hired"))!.Items.Select(c => c.Id));
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.GetAsync("/api/v1/hr/recruitment/candidates?stage=Nope")).StatusCode);

        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.candidate_stage_changes SET to_stage = 'Applied' WHERE candidate_id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.candidate_stage_changes WHERE candidate_id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.candidates SET stage = 'Interview', revision = revision + 1, hired_employee_id = NULL WHERE id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.candidates WHERE id = '{id}'"));
    }

    [Fact]
    public async Task Background_checks_performance_and_discipline_are_validated_append_only_and_listed_by_cursor()
    {
        var adder = await HrApi.UserWith(api, Adder);
        var (employee, number, _) = await HrApi.Hire(adder);
        var candidate = Guid.NewGuid();
        await adder.PostAsJsonAsync("/api/v1/hr/recruitment/candidates", new { requestId = candidate, firstName = "Can", lastName = "Aday", position = "Krupiye", reasonCode = "HR" });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        object Check(Guid id, Guid? e, Guid? c, string result = "Passed", DateOnly? until = null) =>
            new { requestId = id, employeeId = e, candidateId = c, kind = "Criminal", result, validUntil = until, reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(Guid.NewGuid(), employee, candidate))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(Guid.NewGuid(), null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(Guid.NewGuid(), employee, null, "Nope"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(Guid.NewGuid(), employee, null, "Passed", today.AddDays(-1)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(Guid.NewGuid(), null, Guid.NewGuid()))).StatusCode);
        var first = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(first, employee, null, "Pending"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(first, employee, null, "Pending"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(first, employee, null, "Failed"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(Guid.NewGuid(), employee, null, "Passed", today.AddDays(90)))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/background-checks", Check(Guid.NewGuid(), null, candidate))).StatusCode);
        var page = (await adder.GetFromJsonAsync<Page<BackgroundCheckView>>($"/api/v1/hr/background-checks?employeeId={employee}&limit=1"))!;
        Assert.Equal("Passed", Assert.Single(page.Items).Result);
        var next = (await adder.GetFromJsonAsync<Page<BackgroundCheckView>>($"/api/v1/hr/background-checks?employeeId={employee}&limit=1&cursor={page.NextCursor}"))!;
        Assert.Equal("Pending", Assert.Single(next.Items).Result);
        Assert.Single((await adder.GetFromJsonAsync<Page<BackgroundCheckView>>($"/api/v1/hr/background-checks?candidateId={candidate}"))!.Items);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.background_checks SET result = 'Passed' WHERE id = '{first}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.background_checks WHERE id = '{first}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.background_checks SET employee_id = NULL, candidate_id = NULL WHERE id = '{first}'"));

        var review = Guid.NewGuid();
        object Review(Guid id, int score = 4) => new { requestId = id, employeeId = employee, periodStart = "2026-01-01", periodEnd = "2026-06-30", score, comment = "Güvenilir", reasonCode = "HR" };
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync("/api/v1/hr/performance-reviews", Review(Guid.NewGuid(), 6))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/performance-reviews", Review(review))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/performance-reviews", Review(review))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/performance-reviews", Review(review, 2))).StatusCode);
        Assert.Single((await adder.GetFromJsonAsync<Page<PerformanceView>>($"/api/v1/hr/performance-reviews?employeeId={employee}"))!.Items);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.performance_reviews SET score = 5 WHERE id = '{review}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.performance_reviews WHERE id = '{review}'"));

        var discipline = Guid.NewGuid();
        object Record(Guid id, string kind = "Written") => new { requestId = id, employeeId = employee, kind, date = today, description = "Geç kalma", reasonCode = "HR" };
        Assert.Equal(HttpStatusCode.BadRequest, (await adder.PostAsJsonAsync("/api/v1/hr/discipline-records", Record(Guid.NewGuid(), "Nope"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/discipline-records", Record(discipline))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await adder.PostAsJsonAsync("/api/v1/hr/discipline-records", Record(discipline))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/discipline-records", Record(discipline, "Final"))).StatusCode);
        Assert.Single((await adder.GetFromJsonAsync<Page<DisciplineView>>($"/api/v1/hr/discipline-records?employeeId={employee}"))!.Items);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.discipline_records SET kind = 'Final' WHERE id = '{discipline}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.discipline_records WHERE id = '{discipline}'"));

        // Terminated staff gets no new records; audit events carry only the employee number.
        Assert.Equal(HttpStatusCode.NoContent, (await adder.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/terminate", new { date = today, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adder.PostAsJsonAsync("/api/v1/hr/discipline-records", Record(Guid.NewGuid()))).StatusCode);
        var payloads = (string)(await HrApi.Scalar(api, $"SELECT string_agg(payload::text, ' ') FROM hr.outbox_messages WHERE payload::text LIKE '%{number}%'"))!;
        Assert.DoesNotContain("Geç kalma", payloads, StringComparison.Ordinal);
        Assert.DoesNotContain("Güvenilir", payloads, StringComparison.Ordinal);
    }
}
