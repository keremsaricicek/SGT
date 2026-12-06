using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Credentials;
using Sgt.Modules.HumanResources.Application.Documents;
using Sgt.Modules.HumanResources.Application.Employees;

namespace Sgt.Api.Tests;

/// <summary>Spec 037: gerçek PostgreSQL'de personel kaydı, şifreleme, sözleşme, belge, süreli belge uyarıları ve tetikleyiciler.</summary>
public sealed class HrStaffApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private Task<HttpClient> Staff() => HrApi.UserWith(api, HrApi.Staff);

    [Fact]
    public async Task Lookup_finds_by_name_or_number_pages_and_returns_only_name_and_number()
    {
        var staff = await Staff();
        var (id, number, doc) = await HrApi.Hire(staff);
        await HrApi.Hire(staff);
        await HrApi.Hire(staff);

        var byNumber = (await staff.GetFromJsonAsync<Page<EmployeeLookupItem>>($"/api/v1/hr/employees/lookup?q={number}"))!;
        Assert.Contains(byNumber.Items, x => x.Id == id && x.Number == number);
        var byName = (await staff.GetFromJsonAsync<Page<EmployeeLookupItem>>("/api/v1/hr/employees/lookup?q=Den&limit=2"))!;
        Assert.Equal(2, byName.Items.Count);
        Assert.NotNull(byName.NextCursor);
        var next = (await staff.GetFromJsonAsync<Page<EmployeeLookupItem>>($"/api/v1/hr/employees/lookup?q=Den&limit=2&cursor={byName.NextCursor}"))!;
        Assert.DoesNotContain(next.Items, x => byName.Items.Any(y => y.Id == x.Id));

        var raw = await staff.GetStringAsync("/api/v1/hr/employees/lookup?q=Den&limit=1");
        Assert.DoesNotContain(doc, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("birthDate", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("status", raw, StringComparison.OrdinalIgnoreCase);

        var nobody = await HrApi.UserWith(api);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.GetAsync("/api/v1/hr/employees/lookup?q=Den")).StatusCode);
    }

    [Fact]
    public async Task Hire_is_numbered_idempotent_masked_and_personal_data_is_encrypted_at_rest()
    {
        var staff = await Staff();
        var doc = HrApi.Doc();
        var (id, number, _) = await HrApi.Hire(staff, doc);
        Assert.StartsWith("E", number, StringComparison.Ordinal);

        var view = (await staff.GetFromJsonAsync<EmployeeView>($"/api/v1/hr/employees/{id}"))!;
        Assert.EndsWith(doc[^4..], view.MaskedDocumentNumber, StringComparison.Ordinal);
        Assert.StartsWith("****", view.MaskedDocumentNumber, StringComparison.Ordinal);
        Assert.Equal(60_000m, view.CurrentContract!.MonthlyGross);

        var stored = (string)(await HrApi.Scalar(api, $"SELECT document_encrypted || coalesce(phone_encrypted, '') FROM hr.employees WHERE id = '{id}'"))!;
        Assert.DoesNotContain(doc, stored, StringComparison.Ordinal);
        Assert.DoesNotContain("905550001122", stored, StringComparison.Ordinal);

        var replay = await staff.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            requestId = id, firstName = "Deniz", lastName = "Örnek", birthDate = "1990-05-17", nationality = "TR", documentType = "NationalId", documentNumber = doc,
            phone = "+905550001122", hireDate = "2026-01-01", contract = HrApi.Contract(), reasonCode = "HR",
        });
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<HrApi.Hired>())!.EmployeeId);

        var mismatch = await staff.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            requestId = id, firstName = "Başka", lastName = "Örnek", birthDate = "1990-05-17", nationality = "TR", documentType = "NationalId", documentNumber = doc,
            phone = "+905550001122", hireDate = "2026-01-01", contract = HrApi.Contract(), reasonCode = "HR",
        });
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
    }

    [Fact]
    public async Task Duplicate_document_and_underage_are_rejected_and_permission_is_required()
    {
        var staff = await Staff();
        var doc = HrApi.Doc();
        await HrApi.Hire(staff, doc);
        var body = new
        {
            requestId = Guid.NewGuid(), firstName = "A", lastName = "B", birthDate = "1990-05-17", nationality = "TR", documentType = "NationalId", documentNumber = doc,
            phone = (string?)null, hireDate = "2026-01-01", contract = HrApi.Contract(), reasonCode = "HR",
        };
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/employees", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/v1/hr/employees", body with { birthDate = "2015-01-01", documentNumber = HrApi.Doc() })).StatusCode);

        var nobody = await HrApi.UserWith(api, "hr.employees:view");
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.PostAsJsonAsync("/api/v1/hr/employees", body)).StatusCode);
    }

    [Fact]
    public async Task Parallel_requests_with_same_request_id_write_one_employee()
    {
        var staff = await Staff();
        var id = Guid.NewGuid();
        var doc = HrApi.Doc();
        var body = new
        {
            requestId = id, firstName = "Eş", lastName = "Zamanlı", birthDate = "1990-05-17", nationality = "TR", documentType = "NationalId", documentNumber = doc,
            phone = (string?)null, hireDate = "2026-01-01", contract = HrApi.Contract(), reasonCode = "HR",
        };
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => staff.PostAsJsonAsync("/api/v1/hr/employees", body)));
        Assert.Contains(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(results, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.employees WHERE id = '{id}'"));
    }

    [Fact]
    public async Task Employees_list_by_cursor_and_search_by_number_name_and_document()
    {
        var staff = await Staff();
        var created = new List<(Guid Id, string Number, string Doc)>();
        for (var i = 0; i < 3; i++)
        {
            created.Add(await HrApi.Hire(staff));
        }

        var page = (await staff.GetFromJsonAsync<Page<EmployeeListItem>>("/api/v1/hr/employees?limit=2"))!;
        Assert.Equal(2, page.Items.Count);
        Assert.NotNull(page.NextCursor);
        var next = (await staff.GetFromJsonAsync<Page<EmployeeListItem>>($"/api/v1/hr/employees?limit=2&cursor={page.NextCursor}"))!;
        Assert.True(string.CompareOrdinal(next.Items[0].Number, page.Items[^1].Number) > 0);

        var byNumber = (await staff.GetFromJsonAsync<Page<EmployeeListItem>>($"/api/v1/hr/employees?number={created[1].Number}"))!;
        Assert.Equal(created[1].Id, Assert.Single(byNumber.Items).Id);
        var byDoc = (await staff.GetFromJsonAsync<Page<EmployeeListItem>>($"/api/v1/hr/employees?documentType=NationalId&documentNumber={created[2].Doc}"))!;
        Assert.Equal(created[2].Id, Assert.Single(byDoc.Items).Id);
        var byName = (await staff.GetFromJsonAsync<Page<EmployeeListItem>>("/api/v1/hr/employees?q=Den&limit=100"))!;
        Assert.All(byName.Items, i => Assert.Equal("Deniz", i.FirstName));
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.GetAsync("/api/v1/hr/employees?cursor=abc")).StatusCode);
    }

    [Fact]
    public async Task Contracts_are_append_only_and_terminated_employee_gets_no_new_records()
    {
        var staff = await Staff();
        var (id, _, _) = await HrApi.Hire(staff);
        var contractId = Guid.NewGuid();
        var define = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/contracts", new { requestId = contractId, contract = HrApi.Contract(75_000m, "EUR"), reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Created, define.StatusCode);
        var contracts = (await staff.GetFromJsonAsync<List<ContractView>>($"/api/v1/hr/employees/{id}/contracts"))!;
        Assert.Equal(2, contracts.Count);

        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.contracts SET monthly_gross = 1 WHERE id = '{contractId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.contracts WHERE id = '{contractId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.employees WHERE id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET number = 'E999999' WHERE id = '{id}'"));

        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/terminate", new { date = "2026-06-01", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/terminate", new { date = "2026-06-01", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/contracts", new { requestId = Guid.NewGuid(), contract = HrApi.Contract(), reasonCode = "HR" })).StatusCode);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employees SET status = 'Active', termination_date = NULL WHERE id = '{id}'"));
    }

    [Fact]
    public async Task Documents_are_encrypted_downloadable_with_audit_and_archive_keeps_the_file()
    {
        var staff = await Staff();
        var (id, _, _) = await HrApi.Hire(staff);
        var content = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 sentetik özlük belgesi");
        var upload = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/documents", new { kind = "Contract", fileName = "sozlesme.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String(content), reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var documentId = (await upload.Content.ReadFromJsonAsync<HrApi.IdResponse>())!.Id;

        var bad = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/documents", new { kind = "Contract", fileName = "x.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String("MZ"u8.ToArray()), reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var download = await staff.GetAsync($"/api/v1/hr/employees/{id}/documents/{documentId}/content?reasonCode=HR");
        Assert.Equal(content, await download.Content.ReadAsByteArrayAsync());
        Assert.Single((await staff.GetFromJsonAsync<List<EmployeeDocumentView>>($"/api/v1/hr/employees/{id}/documents"))!);

        var key = (string)(await HrApi.Scalar(api, $"SELECT storage_key FROM hr.employee_documents WHERE id = '{documentId}'"))!;
        var archive = await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/documents/{documentId}/archive", new { reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.NoContent, archive.StatusCode);
        Assert.Empty((await staff.GetFromJsonAsync<List<EmployeeDocumentView>>($"/api/v1/hr/employees/{id}/documents"))!);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.GetAsync($"/api/v1/hr/employees/{id}/documents/{documentId}/content?reasonCode=HR")).StatusCode);
        Assert.False(string.IsNullOrEmpty(key));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.employee_documents WHERE id = '{documentId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.employee_documents SET is_archived = false WHERE id = '{documentId}'"));
    }

    [Fact]
    public async Task Credential_alerts_publish_once_per_threshold_and_ignore_renewed_credentials()
    {
        var staff = await Staff();
        var (id, number, _) = await HrApi.Hire(staff);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2));
        async Task<HttpStatusCode> Record(string kind, string label, DateOnly expires) =>
            (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{id}/credentials", new { requestId = Guid.NewGuid(), kind, label, issuedOn = (DateOnly?)null, expiresOn = expires, reasonCode = "HR" })).StatusCode;

        Assert.Equal(HttpStatusCode.Created, await Record("WorkPermit", "İzin eski", today.AddDays(5)));
        Assert.Equal(HttpStatusCode.Created, await Record("WorkPermit", "İzin yeni", today.AddDays(400)));
        Assert.Equal(HttpStatusCode.Created, await Record("License", "Lisans", today.AddDays(20)));

        var first = (await (await staff.PostAsJsonAsync("/api/v1/hr/credential-alerts/run", new { reasonCode = "HR" })).Content.ReadFromJsonAsync<CredentialAlertsPublished>())!;
        var second = (await (await staff.PostAsJsonAsync("/api/v1/hr/credential-alerts/run", new { reasonCode = "HR" })).Content.ReadFromJsonAsync<CredentialAlertsPublished>())!;
        Assert.True(first.Published >= 1);
        Assert.Equal(0, second.Published);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.credential_warnings w JOIN hr.credentials c ON c.id = w.credential_id AND c.tenant_id = w.tenant_id WHERE c.employee_id = '{id}'"));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.outbox_messages WHERE type LIKE '%StaffCredentialExpiringV1%' AND payload::text LIKE '%{number}%'"));
        Assert.NotNull(await HrApi.Exec(api, "DELETE FROM hr.credential_warnings"));
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/v1/hr/credential-alerts/run", new { thresholds = new[] { -3 }, reasonCode = "HR" })).StatusCode);
    }

    [Fact]
    public async Task Staff_changes_reach_audit_without_personal_data()
    {
        var staff = await Staff();
        var (_, number, doc) = await HrApi.Hire(staff);
        var payloads = (string)(await HrApi.Scalar(api, $"SELECT string_agg(payload::text, ' ') FROM hr.outbox_messages WHERE payload::text LIKE '%{number}%'"))!;
        Assert.Contains("EmployeeHired", payloads, StringComparison.Ordinal);
        Assert.DoesNotContain(doc, payloads, StringComparison.Ordinal);
        Assert.DoesNotContain("Örnek", payloads, StringComparison.Ordinal);
    }
}
