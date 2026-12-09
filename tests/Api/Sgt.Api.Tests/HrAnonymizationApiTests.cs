using System.Net;
using System.Net.Http.Json;

namespace Sgt.Api.Tests;

/// <summary>Spec 054 KK2 + KK4: personel anonimleştirme (saklama süresi sunucu kaydına bağlı, dört göz, ilişkili kişisel veri maskeleme) ve tetikleyici kapsamı; gerçek PostgreSQL.</summary>
public sealed class HrAnonymizationApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] StaffPermissions =
    [
        .. HrApi.Staff, "hr.employees:view", "hr.employees:anonymize_request", "hr.recruitment:manage", "hr.recruitment:hire", "hr.performance:record", "hr.discipline:record", "hr.gaming_ban:add",
    ];

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Saklama süresinin dolduğunu göstermek için kaydı geriye çeker (yalnız testte, tetikleyici geçici kapatılır).</summary>
    private async Task Elapse(Guid employee) =>
        Assert.Null(await HrApi.Exec(api, $"ALTER TABLE hr.employees DISABLE TRIGGER employees_guard; UPDATE hr.employees SET termination_date = DATE '2015-06-01', terminated_recorded_at = TIMESTAMPTZ '2015-06-02 09:00+00' WHERE id = '{employee}'; ALTER TABLE hr.employees ENABLE TRIGGER employees_guard;"));

    private static async Task<(Guid Id, string Number)> Terminated(HttpClient staff, string? terminatedOn = null)
    {
        var (id, number, _) = await HrApi.Hire(staff, hireDate: "2026-01-01");
        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/terminate", new { date = terminatedOn ?? "2026-06-01", reasonCode = "HR" })).StatusCode);
        return (id, number);
    }

    [Fact]
    public async Task Termination_rejects_future_and_too_old_dates_and_records_the_server_time()
    {
        var staff = await HrApi.UserWith(api, StaffPermissions);
        var (a, _, _) = await HrApi.Hire(staff, hireDate: "2026-01-01");
        var (b, _, _) = await HrApi.Hire(staff, hireDate: "2026-01-01");

        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{a}/terminate", new { date = Today.AddDays(3), reasonCode = "HR" })).StatusCode);
        var (veryOld, _, _) = await HrApi.Hire(staff, hireDate: "2020-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{veryOld}/terminate", new { date = "2020-06-01", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{b}/terminate", new { date = "2026-06-01", reasonCode = "HR" })).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employees WHERE id = '{b}' AND terminated_recorded_at > now() - interval '5 minutes'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET terminated_recorded_at = TIMESTAMPTZ '2015-01-01 00:00+00' WHERE id = '{b}'"));
    }

    [Fact]
    public async Task Backdated_termination_cannot_shorten_the_retention_period()
    {
        var staff = await HrApi.UserWith(api, StaffPermissions);
        var (employee, _) = await Terminated(staff, "2026-01-05"); // girilen iş sonu eski, sunucu kaydı şimdi

        var response = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("RetentionNotElapsed", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anonymization_respects_retention_needs_a_second_user_and_masks_linked_personal_data_in_the_same_transaction()
    {
        var staff = await HrApi.UserWith(api, StaffPermissions);
        var approver = await HrApi.UserWith(api, "hr.employees:anonymize_approve", "hr.employees:view");

        // Aday -> işe alım: aday satırı çalışana bağlanır (hired_employee_id).
        var candidate = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/recruitment/candidates", new { requestId = candidate, firstName = "Ece", lastName = "Aday", contact = "ece@example.test", position = "Krupiye", reasonCode = "HR" })).StatusCode);
        foreach (var stage in new[] { "Interview", "Offer" })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{candidate}/stage", new { stage, reasonCode = "HR" })).StatusCode);
        }

        var old = Guid.NewGuid();
        var hired = await staff.PostAsJsonAsync($"/api/v1/hr/recruitment/candidates/{candidate}/hire", new
        {
            requestId = old, firstName = "Ece", lastName = "Aday", birthDate = "1992-02-02", nationality = "TR", documentType = "NationalId", documentNumber = HrApi.Doc(), phone = "+905550003344",
            hireDate = "2026-02-01", contract = HrApi.Contract(), reasonCode = "HR",
        });
        Assert.Equal(HttpStatusCode.Created, hired.StatusCode);
        var number = (await hired.Content.ReadFromJsonAsync<HrApi.Hired>())!.EmployeeNumber;

        // Çalışana bağlı belge, serbest metinler.
        var content = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 1, 2, 3 };
        var upload = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/documents", new { kind = "Contract", fileName = "ece-sozlesme.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String(content), reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = (await upload.Content.ReadFromJsonAsync<HrApi.IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/performance-reviews", new { requestId = Guid.NewGuid(), employeeId = old, periodStart = "2026-02-01", periodEnd = "2026-06-30", score = 4, comment = "Kişisel yorum", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/discipline-records", new { requestId = Guid.NewGuid(), employeeId = old, kind = "Written", date = Today, description = "Kişisel açıklama", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/gaming-ban", new { requestId = Guid.NewGuid(), reason = "Kişisel neden", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/terminate", new { date = "2026-06-01", reasonCode = "HR" })).StatusCode);

        // Başka (anonimleşmeyen) çalışanın verisi etkilenmemeli.
        var (other, _, _) = await HrApi.Hire(staff, hireDate: "2026-01-01");
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/performance-reviews", new { requestId = Guid.NewGuid(), employeeId = other, periodStart = "2026-02-01", periodEnd = "2026-06-30", score = 3, comment = "Başkasının yorumu", reasonCode = "HR" })).StatusCode);

        var (recent, _) = await Terminated(staff);
        var (active, _, _) = await HrApi.Hire(staff);
        var early = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{recent}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });
        var stillActive = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{active}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });
        await Elapse(old);
        var request = Guid.NewGuid();
        var open = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations", new { requestId = request, reasonCode = "KVKK" });
        var self = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations/{request}/decision", new { approve = true, reasonCode = "KVKK" });

        // Onaydan önce: kişisel alanlar ve ilişkili metinler doğrudan değiştirilemez.
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'Gizli' WHERE id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.performance_reviews SET comment = '[anonim]' WHERE employee_id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.candidates SET first_name = 'ANON', last_name = 'ANON-x', contact_encrypted = NULL WHERE id = '{candidate}'"));

        var approved = await approver.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations/{request}/decision", new { approve = true, reasonCode = "KVKK" });
        var again = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });

        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stillActive.StatusCode);
        Assert.Equal(HttpStatusCode.Created, open.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // Personel kaydı + ilişkili kişisel veri aynı işlemde maskelendi.
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employees WHERE id = '{old}' AND first_name = 'ANON' AND last_name LIKE 'ANON-%' AND phone_encrypted IS NULL AND anonymized_at IS NOT NULL AND number = '{number}'"));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.candidates WHERE id = '{candidate}' AND first_name = 'ANON' AND last_name LIKE 'ANON-%' AND contact_encrypted IS NULL AND stage = 'Hired' AND hired_employee_id = '{old}'"));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employee_documents WHERE id = '{document}' AND file_name LIKE 'ANON-%' AND file_name NOT LIKE '%ece%'"));
        Assert.False((await staff.GetAsync($"/api/v1/hr/employees/{old}/documents/{document}/content?reasonCode=HR")).IsSuccessStatusCode); // dosya diskten silindi
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.performance_reviews WHERE employee_id = '{old}' AND comment = '[anonim]' AND score = 4"));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.discipline_records WHERE employee_id = '{old}' AND description = '[anonim]'"));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.staff_gaming_bans WHERE employee_id = '{old}' AND reason = '[anonim]'"));

        // BİLEREK KALANLAR (yasal saklama / değer kaydı): sözleşme, aday aşama geçmişi, belge satırı, performans/disiplin/yasak kayıtlarının kendisi.
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.contracts WHERE employee_id = '{old}' AND monthly_gross > 0"));
        Assert.True((long)(await HrApi.Scalar(api, $"SELECT count(*) FROM hr.candidate_stage_changes WHERE candidate_id = '{candidate}'"))! >= 3);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employee_documents WHERE employee_id = '{old}'"));
        // Başka çalışanın verisi etkilenmedi.
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.performance_reviews WHERE employee_id = '{other}' AND comment = 'Başkasının yorumu'"));

        // Geri alınamaz, silinemez, başka alan değişmez.
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'Geri' WHERE id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET anonymized_at = NULL WHERE id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.employees WHERE id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.employee_anonymizations WHERE id = '{request}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.performance_reviews SET score = 5 WHERE employee_id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.performance_reviews SET comment = '[anonim]' WHERE employee_id = '{other}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.discipline_records WHERE employee_id = '{old}'"));
        // Kapsam: aktif/anonimleşmemiş personelin işareti elle yazılamaz.
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'ANON', last_name = 'ANON-x', birth_date = DATE '1900-01-01', anonymized_at = now() WHERE id = '{active}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'ANON', last_name = 'ANON-x', birth_date = DATE '1900-01-01', anonymized_at = now(), nationality = 'DE' WHERE id = '{recent}'"));
    }
}
