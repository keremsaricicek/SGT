using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.DirectComps;

/// <summary>Verme/onay anında okunan ayar, verenin günlük toplamı ve saat.</summary>
public sealed record CompContext(CompPolicy Policy, decimal GivenTodayTry, DateTimeOffset Now);

public sealed class CompContextReader(ICompPolicyStore policies, IDirectCompRepository comps, IClock clock)
{
    public async Task<CompContext> For(TenantId tenantId, UserId giver, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var day = BusinessDay.For(clock.LocalToday());
        return new CompContext(await policies.Current(tenantId, ct), await comps.EffectiveTotalTry(tenantId, giver, day, ct), now);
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
