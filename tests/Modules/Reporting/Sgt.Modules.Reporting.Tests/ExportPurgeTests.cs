using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Export;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Tests;

/// <summary>Denetim 2026-12-05: içerik temizliği kuyruk hiç boşalmasa da zamanlayıcıyla çalışır.</summary>
public sealed class ExportPurgeTests
{
    [Fact]
    public async Task Purge_runs_on_a_timer_even_when_the_queue_is_never_idle()
    {
        var jobs = new BusyJobs();
        var clock = new MutableClock();
        var services = new ServiceCollection();
        services.AddSingleton<IExportJobRepository>(jobs);
        services.AddSingleton<ICommandHandler<ProcessExportCommand>>(new NoopHandler());
        var worker = new Sgt.Modules.Reporting.Infrastructure.ExportWorkerService(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<Sgt.Modules.Reporting.Infrastructure.ExportWorkerService>.Instance);

        Assert.True(await worker.RunOnce(default)); // iş var
        Assert.Equal(1, jobs.Purges);
        Assert.True(await worker.RunOnce(default));
        Assert.Equal(1, jobs.Purges); // aralık dolmadı
        clock.Now = clock.Now.AddMinutes(11);
        Assert.True(await worker.RunOnce(default)); // kuyruk hâlâ dolu
        Assert.Equal(2, jobs.Purges);
        Assert.Equal(clock.Now - TimeSpan.FromDays(7), jobs.LastCutoff);
    }

    private sealed class MutableClock : IClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

        public DateTimeOffset UtcNow => Now;
    }

    private sealed class NoopHandler : ICommandHandler<ProcessExportCommand>
    {
        public Task<Result> Handle(ProcessExportCommand command, CancellationToken ct) => Task.FromResult(Result.Success());
    }

    private sealed class BusyJobs : IExportJobRepository
    {
        public int Purges { get; private set; }

        public DateTimeOffset LastCutoff { get; private set; }

        public void Add(ExportJob job) => throw new NotSupportedException();

        public Task<ExportJob?> Get(TenantId tenantId, Guid jobId, CancellationToken ct) => throw new NotSupportedException();

        public Task<ExportJobView?> View(TenantId tenantId, Guid jobId, CancellationToken ct) => throw new NotSupportedException();

        public void SaveResult(ExportJob job) => throw new NotSupportedException();

        public Task<(TenantId TenantId, Guid JobId)?> ClaimNext(DateTimeOffset now, TimeSpan staleAfter, CancellationToken ct) =>
            Task.FromResult<(TenantId, Guid)?>((new TenantId(Guid.NewGuid()), Guid.NewGuid()));

        public Task<int> PurgeContentBefore(DateTimeOffset cutoff, CancellationToken ct)
        {
            Purges++;
            LastCutoff = cutoff;
            return Task.FromResult(0);
        }
    }
}
