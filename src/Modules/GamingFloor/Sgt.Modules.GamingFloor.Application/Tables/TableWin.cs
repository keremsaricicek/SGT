using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Application.Ports;

namespace Sgt.Modules.GamingFloor.Application.Tables;

/// <summary>[From, To) aralığında kapanan masa oturumlarının win hesabı (Spec 057). En çok 31 gün.</summary>
public sealed record GetTableWinQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

/// <summary>
/// Win = kapanış + credit + drop − açılış − fill (masa para biriminde). Kapanış envanteri girilmediyse Win null (hesaplanamadı).
/// Drop, oturumun kapandığı iş gününün onaylı sayımıdır ve aynı masanın o gün son oturumuna yazılır (çift sayım olmaz).
/// </summary>
public sealed record TableWinView(
    Guid SessionId, string TableCode, string Currency, DateTimeOffset OpenedAt, DateTimeOffset ClosedAt, decimal OpeningStock, decimal? ClosingStock,
    decimal Fills, decimal Credits, decimal Drop, decimal? Win);

public sealed class GetTableWinHandler(ITableRepository tables, ITableFlowQuery flow) : IQueryHandler<GetTableWinQuery, IReadOnlyList<TableWinView>>
{
    public const int MaxRows = 200;

    public async Task<IReadOnlyList<TableWinView>> Handle(GetTableWinQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var to = query.To;
        var from = query.From;
        if (to <= from)
        {
            return [];
        }

        if (to - from > TimeSpan.FromDays(31))
        {
            from = to.AddDays(-31);
        }

        var sessions = await tables.ClosedSessions(query.TenantId, from, to, MaxRows, ct);
        var result = new List<TableWinView>();
        foreach (var s in sessions)
        {
            var closed = s.Session.ClosedAt!.Value;
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(closed, BusinessCalendar.TimeZone).DateTime);
            var lastOfDay = !sessions.Any(o => o.TableCode == s.TableCode && o.Session.ClosedAt > closed
                && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(o.Session.ClosedAt!.Value, BusinessCalendar.TimeZone).DateTime) == date);
            var f = await flow.Flow(query.TenantId, s.TableCode, s.Currency, s.Session.OpenedAt, closed.AddTicks(1), date, ct);
            var drop = lastOfDay ? f.Drop : 0m;
            decimal? win = s.Session.ClosingStock is { } c ? c + f.Credits + drop - s.Session.OpeningStock - f.Fills : null;
            result.Add(new TableWinView(s.Session.Id, s.TableCode, s.Currency, s.Session.OpenedAt, closed, s.Session.OpeningStock, s.Session.ClosingStock, f.Fills, f.Credits, drop, win));
        }

        return result;
    }
}
