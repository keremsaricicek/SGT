using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Incidents;
using Sgt.Modules.Slot.Application.Machines;
using Sgt.Modules.Slot.Application.Meters;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Infrastructure;

/// <summary>
/// Development için sentetik S Slot verisi: 30 makine ve 7 günlük sayaç, bir arıza kaydı, bir düzeltme ve bir "sayaç düştü" uyarısı.
/// Tenant'ta makine varsa hiçbir şey yazmaz (tekrar çalıştırılabilir). Tüm veri uydurmadır; S Plus'a olay yayınlanmaz.
/// </summary>
public static class SlotDevelopmentSeed
{
    public const int Machines = 30;
    public const int Days = 7;

    private const int RandomSeed = 20_261_205;
    private static readonly string[] Brands = ["Demo Gaming", "Atlas Slot", "Kuzey Oyun"];
    private static readonly string[] Locations = ["Salon A", "Salon B", "VIP"];
    private static readonly decimal[] Denominations = [0.01m, 0.05m, 0.10m, 0.25m, 1.00m];

    public static async Task Run(IServiceProvider services, TenantId tenant, UserId actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if ((await sp.GetRequiredService<IQueryHandler<ListMachinesQuery, IReadOnlyList<MachineSummary>>>().Handle(new ListMachinesQuery(tenant, 0, 1), ct)).Count > 0)
        {
            return;
        }

        var audit = new AuditContext(actor, "DEV-SEED", ReasonCode.Of("DEV_SEED"), Guid.NewGuid());
        var define = sp.GetRequiredService<ICommandHandler<DefineMachineCommand, Guid>>();
#pragma warning disable CA5394 // Güvenlik amacı yok: tekrarlanabilir sentetik veri için sabit tohum.
        var random = new Random(RandomSeed);
#pragma warning restore CA5394
        var assets = new List<(string Asset, decimal Denomination)>();
        for (var i = 1; i <= Machines; i++)
        {
            var asset = "SS-" + i.ToString("D3", CultureInfo.InvariantCulture);
            var denomination = Denominations[random.Next(Denominations.Length)];
            var created = await define.Handle(new DefineMachineCommand(
                tenant, asset, Locations[i % Locations.Length], Brands[i % Brands.Length], "Model " + ((i % 9) + 1).ToString(CultureInfo.InvariantCulture),
                denomination, SupportedCurrencies.Base, 92m + (i % 4), audit), ct);
            Require(created, asset);
            assets.Add((asset, denomination));
        }

        var recorder = sp.GetRequiredService<MeterRecorder>();
        var today = sp.GetRequiredService<IClock>().LocalToday();
        var totals = assets.ToDictionary(a => a.Asset, _ => SlotMeters.Zero);
        for (var d = Days; d >= 1; d--)
        {
            var day = today.AddDays(-d);
            var readAt = BusinessDay.For(day).Start.AddHours(23.75);
            foreach (var (asset, denomination) in assets)
            {
                var coinIn = decimal.Round(random.Next(1_500, 30_000), 2);
                var coinOut = decimal.Round(coinIn * (0.86m + ((decimal)random.NextDouble() * 0.09m)), 2);
                var jackpot = random.NextDouble() < 0.02 ? decimal.Round(coinIn * 0.3m, 2) : 0m;
                var games = (long)decimal.Ceiling(coinIn / (denomination * random.Next(10, 40)));
                var cashDrop = decimal.Round(coinIn * 0.4m, 2);
                totals[asset] = totals[asset].Plus(new SlotMeters(coinIn, coinOut, jackpot, games, cashDrop));
                var result = await recorder.Record(
                    tenant,
                    new MeterReadingInput(asset, readAt, totals[asset], ReadingMethod.Device, $"SEED|{asset}|{day:yyyyMMdd}", false, null),
                    audit, new RecordOptions(WriteAudit: false, PublishToCasino: false), ct);
                Require(result, asset);
            }
        }

        // Uyarı: son okumadan küçük sayaç gelir; reddedilir ve uyarı üretir.
        var last = totals["SS-003"];
        var rejected = await recorder.Record(
            tenant,
            new MeterReadingInput("SS-003", sp.GetRequiredService<IClock>().UtcNow.AddMinutes(-1), last with { CoinIn = last.CoinIn - 500m }, ReadingMethod.Device, "SEED|SS-003|DECREASE", false, null),
            audit, new RecordOptions(WriteAudit: false, PublishToCasino: false), ct);
        if (rejected.IsSuccess)
        {
            throw new InvalidOperationException("Seed: düşen sayaç reddedilmeliydi.");
        }

        Require(await sp.GetRequiredService<ICommandHandler<OpenIncidentCommand, Guid>>().Handle(
            new OpenIncidentCommand(tenant, "SS-007", IncidentKind.Fault, "Banknot okuyucu kağıt sıkışması.", "SEED|INC-1", audit), ct), "SS-007");
    }

    private static void Require(Result result, string what)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"S Slot seed hatası ({what}): {result.Error.Code}");
        }
    }

    private static void Require<T>(Result<T> result, string what)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"S Slot seed hatası ({what}): {result.Error.Code}");
        }
    }
}
