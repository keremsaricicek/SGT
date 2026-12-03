using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.History;

public sealed record GetPlayerHistoryQuery(TenantId TenantId, PlayerId PlayerId, DateOnly From, DateOnly To);

/// <summary>Geçmiş satırı; detay kişisel veri içermez (Spec 005 KK11).</summary>
public sealed record PlayerHistoryEntry(string Kind, string Detail, Guid Actor, string Terminal, string ReasonCode, DateTimeOffset OccurredAt);

/// <summary>Tarih sınırlı oyuncu geçmişi (Spec 020 KK2). Tarihler işletme günüdür (Asia/Famagusta).</summary>
public sealed class GetPlayerHistoryHandler(IPlayerRepository players, IPlayerHistoryReader history)
    : IQueryHandler<GetPlayerHistoryQuery, Result<IReadOnlyList<PlayerHistoryEntry>>>
{
    public const int MaxDays = 92;
    public const int MaxResults = 200;

    public static readonly Error InvalidRange = new("Player.HistoryRangeInvalid", $"Tarih aralığı geçerli olmalı: başlangıç <= bitiş, en çok {MaxDays} gün.");

    public async Task<Result<IReadOnlyList<PlayerHistoryEntry>>> Handle(GetPlayerHistoryQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.From > query.To || query.To.DayNumber - query.From.DayNumber + 1 > MaxDays)
        {
            return InvalidRange;
        }

        if (await players.Get(query.TenantId, query.PlayerId, ct) is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var from = StartOfDayUtc(query.From);
        var to = StartOfDayUtc(query.To.AddDays(1));
        return Result.Success<IReadOnlyList<PlayerHistoryEntry>>(await history.Between(query.TenantId, query.PlayerId, from, to, MaxResults, ct));
    }

    private static DateTimeOffset StartOfDayUtc(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), BusinessCalendar.TimeZone), TimeSpan.Zero);
}
