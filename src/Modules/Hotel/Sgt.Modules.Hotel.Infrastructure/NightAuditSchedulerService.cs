using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Ports;

namespace Sgt.Modules.Hotel.Infrastructure;

/// <summary>
/// Gece denetimi zamanlayıcısı (Spec 084): dakikada bir etkin kiracıları tarar; yerel saat çalışma saatini geçmiş ve kapanmamış iş günü olan kiracıda denetimi çalıştırır.
/// Çift çalışma yok (kiracı kilidi + kapalı gün kaydı); hata bir kiracıyla sınırlı kalır ve servisi düşürmez. Ayar kapalıysa (varsayılan) hiçbir şey yapılmaz.
/// </summary>
internal sealed partial class NightAuditSchedulerService(IServiceScopeFactory scopes, ILogger<NightAuditSchedulerService> logger) : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnce(stoppingToken);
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

            await Task.Delay(Interval, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    /// <summary>Bir tarama: etkin her kiracı kendi kapsamında çalışır. Kapatılan toplam iş günü sayısını döner.</summary>
    internal async Task<int> RunOnce(CancellationToken ct)
    {
        IReadOnlyList<NightAuditSchedule> enabled;
        using (var scope = scopes.CreateScope())
        {
            enabled = await scope.ServiceProvider.GetRequiredService<INightAuditScheduleRepository>().Enabled(ct);
        }

        var total = 0;
        foreach (var schedule in enabled)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<ScheduledNightAuditRunner>().RunTenant(schedule, ct);
                if (result.IsSuccess)
                {
                    total += result.Value;
                }
                else
                {
                    LogTenantFailed(logger, schedule.TenantId.Value, result.Error.Code);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // Bir kiracının hatası diğerlerini engellemez.
            catch (Exception e)
#pragma warning restore CA1031
            {
                LogTenantException(logger, schedule.TenantId.Value, e);
            }
        }

        return total;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Gece denetimi zamanlayıcısı hata verdi")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Zamanlanmış gece denetimi başarısız (kiracı {TenantId}): {Code}")]
    private static partial void LogTenantFailed(ILogger logger, Guid tenantId, string code);

    [LoggerMessage(Level = LogLevel.Error, Message = "Zamanlanmış gece denetimi hata verdi (kiracı {TenantId})")]
    private static partial void LogTenantException(ILogger logger, Guid tenantId, Exception exception);
}
