using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Export;
using Sgt.Modules.Reporting.Application.Ports;

namespace Sgt.Modules.Reporting.Infrastructure;

/// <summary>Bekleyen dışa aktarım işlerini tek tek alıp üretir; saklama süresi dolan dosyaları temizler (Spec 047 KK7).</summary>
internal sealed partial class ExportWorkerService(IServiceScopeFactory scopes, IClock clock, ILogger<ExportWorkerService> logger) : BackgroundService
{
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    internal static readonly TimeSpan PurgeEvery = TimeSpan.FromMinutes(10);
    private DateTimeOffset _lastPurge = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                worked = await RunOnce(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Servis düşmemeli; hata loglanır ve döngü sürer.
            catch (Exception e)
#pragma warning restore CA1031
            {
                LogFailed(logger, e);
            }

            if (!worked)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    internal async Task<bool> RunOnce(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var jobs = scope.ServiceProvider.GetRequiredService<IExportJobRepository>();
        // Saklama temizliği kuyruk yoğun olsa da zamanlayıcıyla çalışır (işçi boşa düşmeyi beklemez).
        var now = clock.UtcNow;
        if (now - _lastPurge >= PurgeEvery)
        {
            await jobs.PurgeContentBefore(now - Retention, ct);
            _lastPurge = now;
        }

        var claimed = await jobs.ClaimNext(now, StaleAfter, ct);
        if (claimed is null)
        {
            return false;
        }

        await scope.ServiceProvider.GetRequiredService<ICommandHandler<ProcessExportCommand>>().Handle(new ProcessExportCommand(claimed.Value.TenantId, claimed.Value.JobId), ct);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Dışa aktarım işçisi hata verdi")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
