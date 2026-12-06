using System.Net;
using System.Net.Http.Json;

namespace Sgt.Api.Tests;

/// <summary>Spec 054 KK2 + KK4: personel anonimleştirme (saklama süresi, dört göz) ve tetikleyici kapsamı; gerçek PostgreSQL.</summary>
public sealed class HrAnonymizationApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static async Task<(Guid Id, string Number)> Terminated(HttpClient staff, string hired, string terminatedOn)
    {
        var (id, number, _) = await HrApi.Hire(staff, hireDate: hired);
        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/terminate", new { date = terminatedOn, reasonCode = "HR" })).StatusCode);
        return (id, number);
    }

    [Fact]
    public async Task Anonymization_respects_retention_needs_a_second_user_and_keeps_contracts_and_identity()
    {
        var staff = await HrApi.UserWith(api, [.. HrApi.Staff, "hr.employees:view", "hr.employees:anonymize_request"]);
        var approver = await HrApi.UserWith(api, "hr.employees:anonymize_approve", "hr.employees:view");
        var (old, number) = await Terminated(staff, "2009-01-01", "2011-01-01");
        var (recent, _) = await Terminated(staff, "2026-01-01", "2026-06-01");
        var (active, _, _) = await HrApi.Hire(staff);

        var early = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{recent}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });
        var stillActive = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{active}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });
        var request = Guid.NewGuid();
        var open = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations", new { requestId = request, reasonCode = "KVKK" });
        var self = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations/{request}/decision", new { approve = true, reasonCode = "KVKK" });

        // Onaydan önce: terminated personelin kişisel alanı doğrudan değiştirilemez.
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'Gizli' WHERE id = '{old}'"));

        var approved = await approver.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations/{request}/decision", new { approve = true, reasonCode = "KVKK" });
        var again = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{old}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });

        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stillActive.StatusCode);
        Assert.Equal(HttpStatusCode.Created, open.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1L, (long)(await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employees WHERE id = '{old}' AND first_name = 'ANON' AND last_name LIKE 'ANON-%' AND phone_encrypted IS NULL AND anonymized_at IS NOT NULL AND number = '{number}'"))!);
        Assert.Equal(1L, (long)(await HrApi.Scalar(api, $"SELECT count(*) FROM hr.contracts WHERE employee_id = '{old}'"))!);

        // Geri alınamaz, silinemez, başka alan değişmez.
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'Geri' WHERE id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET anonymized_at = NULL WHERE id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.employees WHERE id = '{old}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.employee_anonymizations WHERE id = '{request}'"));
        // Kapsam: aktif personelin anonimleştirme işareti ve anonim olmayan terminated personelin kişisel alanı elle yazılamaz.
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'ANON', last_name = 'ANON-x', birth_date = DATE '1900-01-01', anonymized_at = now() WHERE id = '{active}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET first_name = 'ANON', last_name = 'ANON-x', birth_date = DATE '1900-01-01', anonymized_at = now(), nationality = 'DE' WHERE id = '{recent}'"));
    }
}
