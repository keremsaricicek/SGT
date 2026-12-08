using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.DirectComps;

/// <summary>Verme/onay anında okunan ayar, verenin günlük toplamı ve saat.</summary>
public sealed record CompContext(CompPolicy Policy, decimal GivenTodayTry, DateTimeOffset Now);

/// <summary>
/// Verenin iş günü birleşik toplamı: doğrudan comp'lar (Pending + etkin) + iptal edilmemiş kuponlar (TRY). Comp ve kupon aynı kilidi (LockGiverDay) kullanır,
/// böylece iki yoldan paralel verme günlük limiti birlikte aşamaz.
/// </summary>
public sealed class GiverDayTotals(IDirectCompRepository comps, IPromotionRepository promotions)
{
    public Task Lock(TenantId tenantId, UserId giver, BusinessDay day, CancellationToken ct) => comps.LockGiverDay(tenantId, giver, day, ct);

    public async Task<decimal> Total(TenantId tenantId, UserId giver, BusinessDay day, Guid? excludeCompId, CancellationToken ct) =>
        await comps.CommittedTotalTry(tenantId, giver, day, excludeCompId, ct) + await promotions.IssuedTotalTry(tenantId, null, giver.Value, day.Start, day.End, ct);
}

public sealed class CompContextReader(ICompPolicyStore policies, GiverDayTotals totals, IClock clock)
{
    /// <summary>Verme: bugünün iş günü.</summary>
    public Task<CompContext> For(TenantId tenantId, UserId giver, CancellationToken ct) =>
        Load(tenantId, giver, BusinessDay.For(clock.LocalToday()), null, ct);

    /// <summary>Onay: limit, talep gününe göre sayılır; comp kendini saymaz.</summary>
    public Task<CompContext> ForRequestDay(TenantId tenantId, UserId giver, DateTimeOffset requestedAt, Guid compId, CancellationToken ct) =>
        Load(tenantId, giver, BusinessDay.For(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(requestedAt, BusinessCalendar.TimeZone).DateTime)), compId, ct);

    private async Task<CompContext> Load(TenantId tenantId, UserId giver, BusinessDay day, Guid? excludeCompId, CancellationToken ct)
    {
        await totals.Lock(tenantId, giver, day, ct);
        return new CompContext(
            await policies.Current(tenantId, ct), await totals.Total(tenantId, giver, day, excludeCompId, ct), clock.UtcNow);
    }
}

/// <summary>Comp maliyet kuru: TRY için 1; diğerleri için satış kuru (casinonun maliyeti, temkinli). Kur yoksa null.</summary>
public sealed class CompRateProvider(IExchangeRateQuery rates, IClock clock)
{
    public async Task<decimal?> Rate(TenantId tenantId, string currency, CancellationToken ct)
    {
        if (currency == SupportedCurrencies.Base)
        {
            return 1m;
        }

        return (await rates.RateAt(tenantId, currency, clock.UtcNow, ct))?.Sell;
    }
}
