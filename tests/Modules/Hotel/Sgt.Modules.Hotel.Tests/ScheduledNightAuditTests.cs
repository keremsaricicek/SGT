using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Spec 084: zamanlayıcı mantığı — kapalıyken çalışmaz, saat gelmeden çalışmaz, eksik günleri sırayla kapatır, kapanmış günü yeniden yazmaz.</summary>
public sealed class ScheduledNightAuditTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    private sealed class Clock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class FakeAudits(DateOnly? last) : INightAuditRepository
    {
        public Task<NightAuditRun?> Get(TenantId tenantId, DateOnly businessDate, CancellationToken ct) => Task.FromResult<NightAuditRun?>(null);

        public Task<DateOnly?> LastClosed(TenantId tenantId, CancellationToken ct) => Task.FromResult(last);

        public void Add(NightAuditRun run)
        {
        }

        public Task Lock(TenantId tenantId, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<NightAuditRun>> List(TenantId tenantId, DateOnly? before, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<NightAuditRun>>([]);
    }

    private sealed class FakeRun(Func<DateOnly, Result<NightAuditView>>? script = null) : ICommandHandler<RunNightAuditCommand, NightAuditView>
    {
        public List<(DateOnly Day, AuditContext Audit)> Calls { get; } = [];

        public Task<Result<NightAuditView>> Handle(RunNightAuditCommand command, CancellationToken ct)
        {
            Calls.Add((command.BusinessDate, command.Audit));
            return Task.FromResult(script?.Invoke(command.BusinessDate) ?? new NightAuditView(command.BusinessDate, 0, 0, 0, false, DateTimeOffset.UtcNow));
        }
    }

    // KKTC kış saati UTC+2: 09 Aralık 2026 05:00Z = yerel 07:00
    private static readonly DateTimeOffset LocalSeven = new(2026, 12, 9, 5, 0, 0, TimeSpan.Zero);

    private static NightAuditSchedule Schedule(bool enabled, int hour = 3) => new(Tenant, enabled, new TimeOnly(hour, 0));

    [Fact]
    public async Task Disabled_or_before_run_time_does_nothing()
    {
        var run = new FakeRun();
        Assert.Equal(0, (await new ScheduledNightAuditRunner(new FakeAudits(null), run, new Clock(LocalSeven)).RunTenant(Schedule(false), default)).Value);
        Assert.Equal(0, (await new ScheduledNightAuditRunner(new FakeAudits(null), run, new Clock(LocalSeven)).RunTenant(Schedule(true, 8), default)).Value);
        Assert.Empty(run.Calls);
    }

    [Fact]
    public async Task Closes_missing_days_in_order_up_to_yesterday_with_system_actor()
    {
        var run = new FakeRun();
        var result = await new ScheduledNightAuditRunner(new FakeAudits(new DateOnly(2026, 12, 5)), run, new Clock(LocalSeven)).RunTenant(Schedule(true), default);
        Assert.Equal(3, result.Value);
        Assert.Equal([new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8)], run.Calls.Select(c => c.Day));
        Assert.All(run.Calls, c =>
        {
            Assert.Equal(ScheduledNightAuditRunner.SystemActor, c.Audit.Actor);
            Assert.Equal("AUTO_NIGHT_AUDIT", c.Audit.Reason.Value);
        });
    }

    [Fact]
    public async Task First_run_without_history_closes_only_yesterday_and_already_closed_day_is_not_counted()
    {
        var run = new FakeRun();
        Assert.Equal(1, (await new ScheduledNightAuditRunner(new FakeAudits(null), run, new Clock(LocalSeven)).RunTenant(Schedule(true), default)).Value);
        Assert.Equal([new DateOnly(2026, 12, 8)], run.Calls.Select(c => c.Day));

        var closed = new FakeRun(d => new NightAuditView(d, 0, 0, 0, true, DateTimeOffset.UtcNow));
        Assert.Equal(0, (await new ScheduledNightAuditRunner(new FakeAudits(new DateOnly(2026, 12, 7)), closed, new Clock(LocalSeven)).RunTenant(Schedule(true), default)).Value);
    }

    [Fact]
    public async Task Caps_days_per_run_and_stops_at_first_failure()
    {
        var many = new FakeRun();
        Assert.Equal(ScheduledNightAuditRunner.MaxDaysPerRun, (await new ScheduledNightAuditRunner(new FakeAudits(new DateOnly(2026, 11, 1)), many, new Clock(LocalSeven)).RunTenant(Schedule(true), default)).Value);
        Assert.Equal(ScheduledNightAuditRunner.MaxDaysPerRun, many.Calls.Count);

        var failing = new FakeRun(d => d == new DateOnly(2026, 12, 7) ? HotelErrors.AuditOutOfSequence : new NightAuditView(d, 0, 0, 0, false, DateTimeOffset.UtcNow));
        var result = await new ScheduledNightAuditRunner(new FakeAudits(new DateOnly(2026, 12, 5)), failing, new Clock(LocalSeven)).RunTenant(Schedule(true), default);
        Assert.True(result.IsFailure);
        Assert.Equal(2, failing.Calls.Count);
    }
}
