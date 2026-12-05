using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using static Sgt.Modules.Reporting.Application.Reports.ReportFormat;

namespace Sgt.Modules.Reporting.Application.Reports;

/// <summary>Oyuncu değeri (ADT, toplam bahis, kayıp/kazanç, comp, loyalty). Satırlar oyuncu numarasıyla gelir; ad/kimlik raporda yoktur.</summary>
public sealed class PlayerValueReport(IPlayerValueSource source) : IReportDefinition
{
    public string Code => "player-value";

    public string Permission => "report.player:view";

    public string Title => "Oyuncu değeri raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("player", "Oyuncu no"), new("currency", "Para birimi"), new("adt", "ADT (günlük ort. teorik)", true), new("wager", "Toplam bahis", true),
        new("winLoss", "Kayıp/kazanç (oyuncu)", true), new("comp", "Comp", true), new("points", "Loyalty puanı", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        var rows = await source.Rows(tenantId, range, ct);
        return rows is null
            ? ReportData.NoData
            : new ReportData(rows
                .OrderBy(r => r.PlayerNumber, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal)
                .Select(r => (IReadOnlyList<string>)[r.PlayerNumber, r.Currency, Num(r.AverageDailyTheo), Num(r.TotalWager), Num(r.WinLoss), Num(r.CompGiven), Num(r.LoyaltyPoints)])
                .ToList());
    }
}

public sealed class HostReport(IHostActivitySource source) : IReportDefinition
{
    public string Code => "host";

    public string Permission => "report.host:view";

    public string Title => "Host / PR raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("host", "Host"), new("currency", "Para birimi"), new("players", "Oyuncu", true), new("visits", "Ziyaret", true),
        new("theoreticalWin", "Teorik kazanç", true), new("comp", "Comp", true), new("collections", "Tahsilat (marker geri ödeme)", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        var rows = await source.Rows(tenantId, range, ct);
        return rows is null
            ? ReportData.NoData
            : new ReportData(rows
                .OrderBy(r => r.HostName, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal)
                .Select(r => (IReadOnlyList<string>)[r.HostName, r.Currency, Num(r.Players), Num(r.Visits), Num(r.TheoreticalWin), Num(r.CompGiven), Num(r.Collections)])
                .ToList());
    }
}
