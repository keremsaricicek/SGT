using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.GamingFloor.Application.Ports;

namespace Sgt.Modules.GamingFloor.Application.Hands;

public sealed record GetTableChipsQuery(TenantId TenantId, Guid TableId);

/// <summary>Koltuktaki oyuncu: önündeki chip ve oynanan miktar (toplam bahis). Ad/belge yoktur.</summary>
public sealed record SeatChipsView(
    Guid RatingId, int? Seat, Guid PlayerId, string? PlayerNumber, decimal OpeningChips, decimal ChipsInFront, decimal TotalWagered, int HandCount,
    DateTimeOffset StartedAt, DateTimeOffset? LastEntryAt);

/// <summary>HouseResult göstergedir (oturumdaki el değişimlerinin ters işaretlisi); otoritatif stok Finance'tedir (Spec 028 KK4).</summary>
public sealed record TableChipsView(
    Guid TableId, string Code, string Currency, bool IsOpen, decimal OpeningStock, decimal HouseResult, IReadOnlyList<SeatChipsView> Players);

/// <summary>Masanın canlı chip görünümü (Spec 028 KK2).</summary>
public sealed class GetTableChipsHandler(ITableRepository tables, IRatingRepository ratings, IPlayerStatusQuery players)
    : IQueryHandler<GetTableChipsQuery, TableChipsView?>
{
    public async Task<TableChipsView?> Handle(GetTableChipsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var table = await tables.Get(query.TenantId, query.TableId, ct);
        if (table is null)
        {
            return null;
        }

        var session = table.OpenSession;
        var running = (await ratings.Running(query.TenantId, table.Id, ct)).OrderBy(r => r.Seat ?? int.MaxValue).ThenBy(r => r.StartedAt).ToList();
        var statuses = await players.GetStatuses(query.TenantId, running.Select(r => r.PlayerId).ToList(), ct); // koltuk başına değil, tek okuma
        var seats = running.Select(r => new SeatChipsView(
            r.Id, r.Seat, r.PlayerId, statuses.GetValueOrDefault(r.PlayerId)?.PlayerNumber, r.OpeningChips, r.ChipsInFront, r.TotalBet, r.HandCount, r.StartedAt, r.LastEntryAt)).ToList();

        var houseResult = session is null ? 0m : -await ratings.HandResultSince(query.TenantId, table.Id, session.OpenedAt, ct);
        return new TableChipsView(table.Id, table.Code, table.Currency, table.IsOpen, session?.OpeningStock ?? 0m, houseResult, seats);
    }
}
