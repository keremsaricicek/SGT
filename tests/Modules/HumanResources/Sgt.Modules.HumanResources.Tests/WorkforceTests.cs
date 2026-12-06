using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Tests;

/// <summary>Spec 038: vardiya, devam sırası, izin ve mesai kuralları (saf domain).</summary>
public sealed class WorkforceTests
{
    private static Employee NewEmployee(bool terminated = false)
    {
        var employee = Employee.Hire(new EmployeeId(Guid.NewGuid()), T.Tenant, EmployeeNumber.FromSequence(1), T.Details().Normalize(T.Today).Value, new DateOnly(2026, 1, 1), T.Today, T.Audit(), T.Now).Value;
        if (terminated)
        {
            employee.Terminate(T.Today, T.Today, T.Now);
        }

        return employee;
    }

    private static DateTimeOffset At(int hour) => new(2026, 12, 4, hour, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(8, 8, false)]
    [InlineData(8, 12, true)]
    [InlineData(0, 17, false)]
    public void Shift_duration_must_be_between_15_minutes_and_16_hours(int startHour, int endHour, bool ok) =>
        Assert.Equal(ok, ShiftAssignment.Plan(Guid.NewGuid(), NewEmployee(), At(startHour), At(endHour), "Pit-1", T.Audit(), T.Now).IsSuccess);

    [Fact]
    public void Shift_requires_area_and_active_employee_and_cancels_once()
    {
        Assert.True(ShiftAssignment.Plan(Guid.NewGuid(), NewEmployee(), At(8), At(12), " ", T.Audit(), T.Now).IsFailure);
        Assert.Equal(HrErrors.EmployeeTerminated, ShiftAssignment.Plan(Guid.NewGuid(), NewEmployee(true), At(8), At(12), "Pit", T.Audit(), T.Now).Error);
        var shift = ShiftAssignment.Plan(Guid.NewGuid(), NewEmployee(), At(8), At(12), "Pit", T.Audit(), T.Now).Value;
        Assert.True(shift.Cancel().IsSuccess);
        Assert.Equal(HrErrors.ShiftCancelled, shift.Cancel().Error);
    }

    [Fact]
    public void Attendance_must_alternate_in_and_out_and_not_go_back_in_time()
    {
        var employee = NewEmployee();
        var first = AttendanceRecord.Create(Guid.NewGuid(), employee, null, AttendanceDirection.In, At(8), AttendanceSource.Card, T.Audit(), T.Now).Value;
        Assert.Equal(1, first.Seq);
        Assert.Equal(HrErrors.InvalidDirection, AttendanceRecord.Create(Guid.NewGuid(), employee, first, AttendanceDirection.In, At(9), AttendanceSource.Card, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.AttendanceInPast, AttendanceRecord.Create(Guid.NewGuid(), employee, first, AttendanceDirection.Out, At(7), AttendanceSource.Manual, T.Audit(), T.Now).Error);
        var second = AttendanceRecord.Create(Guid.NewGuid(), employee, first, AttendanceDirection.Out, At(10), AttendanceSource.Card, T.Audit(), T.Now).Value;
        Assert.Equal(2, second.Seq);
        Assert.Equal(AttendanceDirection.In, AttendanceRecord.NextDirection(second));
        Assert.Equal(HrErrors.InvalidDirection, AttendanceRecord.Create(Guid.NewGuid(), employee, null, AttendanceDirection.Out, At(8), AttendanceSource.Card, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Attendance_cannot_be_in_the_future()
    {
        Assert.Equal(HrErrors.AttendanceInPast, AttendanceRecord.Create(Guid.NewGuid(), NewEmployee(), null, AttendanceDirection.In, T.Now.AddHours(2), AttendanceSource.Manual, T.Audit(), T.Now).Error);
    }

    [Theory]
    [InlineData("A1", false)]
    [InlineData("ab-12", false)]
    [InlineData("ab12", true)]
    [InlineData("123456789012345678901", false)]
    public void Card_number_is_four_to_twenty_alphanumerics(string value, bool ok) => Assert.Equal(ok, StaffCardNumber.Parse(value).IsSuccess);

    [Fact]
    public void Card_number_is_never_printed()
    {
        var card = StaffCardNumber.Parse("abcd1234").Value;
        Assert.Equal("ABCD1234", card.Value);
        Assert.DoesNotContain("ABCD1234", card.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Leave_requires_valid_range_and_a_different_user_to_decide()
    {
        var employee = NewEmployee();
        Assert.True(LeaveRequest.Open(Guid.NewGuid(), employee, LeaveKind.Annual, new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 9), T.Audit(), T.Now).IsFailure);
        var requester = UserId.New();
        var leave = LeaveRequest.Open(Guid.NewGuid(), employee, LeaveKind.Sick, new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 12), T.Audit(requester), T.Now).Value;

        Assert.Equal(FourEyesDecision.SameUser, leave.Decide(true, T.Audit(requester), T.Now).Error);
        Assert.True(leave.Decide(true, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, leave.Decide(false, T.Audit(), T.Now).Error);
        Assert.Equal(DecisionStatus.Approved, leave.Status);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(720, true)]
    [InlineData(721, false)]
    public void Overtime_minutes_are_bounded(int minutes, bool ok) =>
        Assert.Equal(ok, OvertimeRequest.Open(Guid.NewGuid(), NewEmployee(), T.Today, minutes, T.Today, T.Audit(), T.Now).IsSuccess);

    [Fact]
    public void Overtime_cannot_be_in_the_future_or_before_hire()
    {
        Assert.True(OvertimeRequest.Open(Guid.NewGuid(), NewEmployee(), T.Today.AddDays(1), 60, T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(OvertimeRequest.Open(Guid.NewGuid(), NewEmployee(), new DateOnly(2025, 12, 31), 60, T.Today, T.Audit(), T.Now).IsFailure);
    }
}
