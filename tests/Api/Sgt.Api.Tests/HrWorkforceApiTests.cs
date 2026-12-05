using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Attendance;
using Sgt.Modules.HumanResources.Application.Leave;
using Sgt.Modules.HumanResources.Application.Scheduling;
using Sgt.Modules.HumanResources.Infrastructure.Devices;

namespace Sgt.Api.Tests;

/// <summary>Spec 038: vardiya, kart ile giriş-çıkış (sahte okuyucu), izin ve fazla mesai; gerçek PostgreSQL.</summary>
public sealed class HrWorkforceApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] Permissions =
    [
        .. HrApi.Staff, "hr.shifts:plan", "hr.attendance:clock", "hr.attendance:correct", "hr.leave:request", "hr.leave:approve", "hr.overtime:request", "hr.overtime:approve",
    ];

    private Task<HttpClient> Staff(params string[] extra) => HrApi.UserWith(api, extra.Length == 0 ? Permissions : extra);

    private static string Card() => $"K{Random.Shared.NextInt64(100_000, 999_999)}";

    private static DateTimeOffset Utc(int dayOffset, int hour) => new(DateTime.UtcNow.Date.AddDays(dayOffset).AddHours(hour), TimeSpan.Zero);

    [Fact]
    public async Task Shifts_are_planned_idempotently_reject_overlaps_and_list_by_cursor()
    {
        var staff = await Staff();
        var (employee, _, _) = await HrApi.Hire(staff);
        var requestId = Guid.NewGuid();
        object Body(Guid id, int start, int end) => new { requestId = id, employeeId = employee, startsAt = Utc(3, start), endsAt = Utc(3, end), area = "Pit-1", reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/shifts", Body(requestId, 8, 16))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/shifts", Body(requestId, 8, 16))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/shifts", Body(requestId, 9, 16))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/shifts", Body(Guid.NewGuid(), 15, 20))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/v1/hr/shifts", new { requestId = Guid.NewGuid(), employeeId = employee, startsAt = Utc(5, 1), endsAt = Utc(5, 22), area = "X", reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/shifts", Body(Guid.NewGuid(), 16, 18))).StatusCode);

        var from = Uri.EscapeDataString(Utc(0, 0).ToString("O"));
        var to = Uri.EscapeDataString(Utc(10, 0).ToString("O"));
        var page = (await staff.GetFromJsonAsync<Page<ShiftView>>($"/api/v1/hr/shifts?from={from}&to={to}&employeeId={employee}&limit=1"))!;
        Assert.Single(page.Items);
        var next = (await staff.GetFromJsonAsync<Page<ShiftView>>($"/api/v1/hr/shifts?from={from}&to={to}&employeeId={employee}&limit=1&cursor={page.NextCursor}"))!;
        Assert.True(next.Items[0].StartsAt > page.Items[0].StartsAt);

        var cancel = await staff.PostAsJsonAsync($"/api/v1/hr/shifts/{page.Items[0].Id}/cancel", new { reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/v1/hr/shifts", Body(Guid.NewGuid(), 9, 12))).StatusCode);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.shifts SET area = 'Başka' WHERE id = '{page.Items[0].Id}'"));
    }

    [Fact]
    public async Task Card_is_encrypted_unique_and_clock_alternates_with_reader_and_idempotent_replay()
    {
        var staff = await Staff();
        var (e1, number, _) = await HrApi.Hire(staff);
        var (e2, _, _) = await HrApi.Hire(staff);
        var card = Card();

        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{e1}/card", new { cardNumber = card, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{e2}/card", new { cardNumber = card, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{e2}/card", new { cardNumber = "x", reasonCode = "HR" })).StatusCode);
        var stored = (string)(await HrApi.Scalar(api, $"SELECT card_encrypted || card_blind_index FROM hr.staff_cards WHERE employee_id = '{e1}'"))!;
        Assert.DoesNotContain(card, stored, StringComparison.OrdinalIgnoreCase);

        var firstId = Guid.NewGuid();
        var clockIn = await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = firstId, cardNumber = card, reasonCode = "HR" });
        var inResult = (await clockIn.Content.ReadFromJsonAsync<AttendanceResult>())!;
        Assert.Equal("In", inResult.Direction);
        Assert.Equal(number, inResult.EmployeeNumber);
        var replay = (await (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = firstId, cardNumber = card, reasonCode = "HR" })).Content.ReadFromJsonAsync<AttendanceResult>())!;
        Assert.Equal(inResult.Id, replay.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = firstId, cardNumber = card, direction = "Out", reasonCode = "HR" })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = Guid.NewGuid(), cardNumber = card, direction = "In", reasonCode = "HR" })).StatusCode);

        // Terminal okuyucusundan (sahte adaptör): kart numarası gövdede yok.
        api.Services.GetRequiredService<SimulatedStaffCardReader>().Present("TEST-PC", card);
        var outResult = (await (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = Guid.NewGuid(), reasonCode = "HR" })).Content.ReadFromJsonAsync<AttendanceResult>())!;
        Assert.Equal("Out", outResult.Direction);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = Guid.NewGuid(), reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = Guid.NewGuid(), cardNumber = Card(), reasonCode = "HR" })).StatusCode);

        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(-1).ToString("O"));
        var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(1).ToString("O"));
        var page = (await staff.GetFromJsonAsync<Page<AttendanceView>>($"/api/v1/hr/attendance?from={from}&to={to}&employeeId={e1}&limit=1"))!;
        Assert.NotNull(page.NextCursor);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.attendance_records SET direction = 'Out' WHERE id = '{firstId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.attendance_records WHERE id = '{firstId}'"));
    }

    [Fact]
    public async Task Cancelled_card_and_terminated_employee_cannot_clock_and_manual_correction_needs_a_gap()
    {
        var staff = await Staff();
        var (employee, _, _) = await HrApi.Hire(staff);
        var card = Card();
        await staff.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/card", new { cardNumber = card, reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = Guid.NewGuid(), cardNumber = card, reasonCode = "HR" })).StatusCode);

        var correction = await staff.PostAsJsonAsync("/api/v1/hr/attendance/corrections", new { requestId = Guid.NewGuid(), employeeId = employee, direction = "Out", at = DateTimeOffset.UtcNow, reasonCode = "FORGOT" });
        Assert.Equal(HttpStatusCode.OK, correction.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/corrections", new { requestId = Guid.NewGuid(), employeeId = employee, direction = "Out", at = DateTimeOffset.UtcNow, reasonCode = "X" })).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.attendance_records WHERE employee_id = '{employee}' AND source = 'Manual'"));

        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/card/cancel", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/clock", new { requestId = Guid.NewGuid(), cardNumber = card, reasonCode = "HR" })).StatusCode);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.staff_cards SET is_active = true WHERE employee_id = '{employee}'"));

        await staff.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/card", new { cardNumber = Card(), reasonCode = "HR" });
        await staff.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/terminate", new { date = "2026-12-01", reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/v1/hr/attendance/corrections", new { requestId = Guid.NewGuid(), employeeId = employee, direction = "In", at = DateTimeOffset.UtcNow, reasonCode = "X" })).StatusCode);
    }

    [Fact]
    public async Task Leave_needs_four_eyes_rejects_overlaps_and_parallel_approvals_settle_once()
    {
        var requester = await Staff();
        var approver = await Staff();
        var (employee, _, _) = await HrApi.Hire(requester);
        var id = Guid.NewGuid();
        object Body(Guid rid, string start, string end) => new { requestId = rid, employeeId = employee, kind = "Annual", startDate = start, endDate = end, reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.Created, (await requester.PostAsJsonAsync("/api/v1/hr/leaves", Body(id, "2027-03-01", "2027-03-05"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await requester.PostAsJsonAsync("/api/v1/hr/leaves", Body(id, "2027-03-01", "2027-03-05"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsJsonAsync("/api/v1/hr/leaves", Body(id, "2027-03-01", "2027-03-06"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsJsonAsync("/api/v1/hr/leaves", Body(Guid.NewGuid(), "2027-03-05", "2027-03-07"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await requester.PostAsJsonAsync("/api/v1/hr/leaves", Body(Guid.NewGuid(), "2027-04-05", "2027-04-01"))).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await requester.PostAsJsonAsync($"/api/v1/hr/leaves/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => approver.PostAsJsonAsync($"/api/v1/hr/leaves/{id}/decision", new { approve = true, reasonCode = "HR" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        var approved = (await requester.GetFromJsonAsync<Page<LeaveView>>($"/api/v1/hr/leaves?status=Approved&employeeId={employee}"))!;
        Assert.Single(approved.Items);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.leave_requests SET end_date = '2027-03-30' WHERE id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.leave_requests WHERE id = '{id}'"));
        Assert.Equal(HttpStatusCode.BadRequest, (await requester.GetAsync("/api/v1/hr/leaves?status=Nope")).StatusCode);
    }

    [Fact]
    public async Task Overtime_needs_four_eyes_and_one_active_request_per_day()
    {
        var requester = await Staff();
        var approver = await Staff();
        var (employee, _, _) = await HrApi.Hire(requester);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2)).AddDays(-1);
        var id = Guid.NewGuid();
        object Body(Guid rid, int minutes) => new { requestId = rid, employeeId = employee, workDate = day, minutes, reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.Created, (await requester.PostAsJsonAsync("/api/v1/hr/overtime", Body(id, 90))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await requester.PostAsJsonAsync("/api/v1/hr/overtime", Body(id, 90))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsJsonAsync("/api/v1/hr/overtime", Body(id, 91))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await requester.PostAsJsonAsync("/api/v1/hr/overtime", Body(Guid.NewGuid(), 30))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await requester.PostAsJsonAsync("/api/v1/hr/overtime", Body(Guid.NewGuid(), 0))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.PostAsJsonAsync($"/api/v1/hr/overtime/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await approver.PostAsJsonAsync($"/api/v1/hr/overtime/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await approver.PostAsJsonAsync($"/api/v1/hr/overtime/{id}/decision", new { approve = false, reasonCode = "HR" })).StatusCode);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.overtime_requests SET minutes = 600 WHERE id = '{id}'"));

        var rejected = Guid.NewGuid();
        var day2 = day.AddDays(-1);
        await requester.PostAsJsonAsync("/api/v1/hr/overtime", new { requestId = rejected, employeeId = employee, workDate = day2, minutes = 45, reasonCode = "HR" });
        await approver.PostAsJsonAsync($"/api/v1/hr/overtime/{rejected}/decision", new { approve = false, reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Created, (await requester.PostAsJsonAsync("/api/v1/hr/overtime", new { requestId = Guid.NewGuid(), employeeId = employee, workDate = day2, minutes = 45, reasonCode = "HR" })).StatusCode);
    }
}
