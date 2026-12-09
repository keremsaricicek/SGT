using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Domain;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.Assistant.Application.Tools;

/// <summary>Günlük özet aracı (Finance ve GamingFloor Contracts sorguları; kişisel veri yok).</summary>
public sealed class DailySummaryTool(IDailyCageQuery cage, IDailyFloorQuery floor, IClock clock) : IAssistantTool
{
    public string Name => AssistantTools.DailySummary;

    public string RequiredPermission => "report.daily:view";

    public async Task<Result<string>> Run(ToolContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var day = BusinessDay.For(clock.LocalToday());
        var cageSummary = await cage.For(context.TenantId, day, ct);
        var floorSummary = await floor.For(context.TenantId, day, ct);
        var lines = new List<string>
        {
            $"Tarih {day.Date:yyyy-MM-dd}: açık vardiya {cageSummary.ShiftsOpen}, kapanan vardiya {cageSummary.ShiftsClosed}, ters kayıt {cageSummary.Reversals}, biten rating {floorSummary.RatingsFinished}.",
        };
        lines.AddRange(cageSummary.Currencies.Select(c => string.Create(CultureInfo.InvariantCulture, $"Kasa {c.Currency}: chip satışı {c.ChipSales}, chip iadesi {c.ChipRedemptions}.")));
        lines.AddRange(floorSummary.Live.Select(l => string.Create(CultureInfo.InvariantCulture, $"Canlı oyun {l.Currency}: casino sonucu {l.CasinoResult}, teorik kazanç {l.TheoreticalWin}.")));
        lines.AddRange(floorSummary.Slots.Select(s => string.Create(CultureInfo.InvariantCulture, $"Slot {s.Currency}: coin-in {s.CoinIn}, makine kazancı {s.MachineWin}.")));
        return string.Join('\n', lines);
    }
}

/// <summary>Canlı salon aracı (GamingFloor Contracts): açık masa, koltuk ve slot durum sayıları.</summary>
public sealed class LiveFloorTool(ILiveFloorQuery floor) : IAssistantTool
{
    public string Name => AssistantTools.LiveFloor;

    public string RequiredPermission => "report.live_floor:view";

    public async Task<Result<string>> Run(ToolContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var tables = await floor.OpenTables(context.TenantId, 1, 200, ct);
        var slots = await floor.Slots(context.TenantId, ct);
        var seats = tables.Items.Sum(t => t.Seats);
        var players = tables.Items.Sum(t => t.Players);
        return $"Açık masa {tables.Total}, koltuk {seats}, oturan oyuncu {players}. Slot toplam {slots.Total}: oynayan {slots.Playing}, boşta {slots.Idle}, çevrimdışı {slots.Offline}.";
    }
}

/// <summary>Oyuncu durumu aracı (CasinoPlayer Contracts): yalnız oyuncu numarası ve kısıt durumu; kişisel veri yok.</summary>
public sealed class PlayerStatusTool(IPlayerStatusQuery players) : IAssistantTool
{
    public string Name => AssistantTools.PlayerStatus;

    public string RequiredPermission => "player.search:view";

    public async Task<Result<string>> Run(ToolContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(arguments);
        if (!arguments.TryGetValue("playerId", out var raw) || !Guid.TryParse(raw, out var playerId))
        {
            return AssistantErrors.InvalidActionParameters;
        }

        var status = await players.GetStatus(context.TenantId, playerId, ct);
        if (status is null)
        {
            return AssistantErrors.PlayerNotFound;
        }

        var restrictions = status.ActiveRestrictions is { Count: > 0 } r ? string.Join(", ", r) : "yok";
        return $"Oyuncu {status.PlayerNumber}: {(status.IsRestricted ? "kısıtlı" : "kısıtlı değil")}; uyarı {(status.HasWarning ? "var" : "yok")}; aktif kısıtlar: {restrictions}.";
    }
}
