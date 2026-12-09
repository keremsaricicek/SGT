using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.History;

/// <summary>İmleç: "ticks.guid" biçiminde (OccurredAt, Id) çiftinden ÖNCEKİ kayıtlar; Limit 1–<see cref="GetPlayerHistoryHandler.MaxLimit"/>.</summary>
public sealed record GetPlayerHistoryQuery(TenantId TenantId, PlayerId PlayerId, DateOnly From, DateOnly To, string? Cursor = null, int Limit = 0);

/// <summary>Geçmiş satırı; detay kişisel veri içermez (Spec 005 KK11).</summary>
public sealed record PlayerHistoryEntry(Guid Id, string Kind, string Detail, Guid Actor, string Terminal, string ReasonCode, DateTimeOffset OccurredAt);

public sealed record PlayerHistoryPage(IReadOnlyList<PlayerHistoryEntry> Items, string? NextCursor);

/// <summary>Tarih sınırlı oyuncu geçmişi (Spec 020 KK2). Tarihler işletme günüdür (Asia/Famagusta).</summary>
public sealed class GetPlayerHistoryHandler(IPlayerRepository players, IPlayerHistoryReader history)
    : IQueryHandler<GetPlayerHistoryQuery, Result<PlayerHistoryPage>>
{
    public const int MaxDays = 92;
    public const int MaxLimit = 200;
    public const int DefaultLimit = 50;

    public static readonly Error InvalidRange = new("Player.HistoryRangeInvalid", $"Tarih aralığı geçerli olmalı: başlangıç <= bitiş, en çok {MaxDays} gün.");

    public static readonly Error InvalidCursor = new("Player.HistoryCursorInvalid", "Sayfa imleci geçersiz.");

    public async Task<Result<PlayerHistoryPage>> Handle(GetPlayerHistoryQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.From > query.To || query.To.DayNumber - query.From.DayNumber + 1 > MaxDays)
        {
            return InvalidRange;
        }

        var limit = Math.Clamp(query.Limit <= 0 ? DefaultLimit : query.Limit, 1, MaxLimit);
        var (before, beforeId) = (default(DateTimeOffset?), default(Guid?));
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            var parts = query.Cursor.Split('.', 2);
            if (parts.Length != 2 || !long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks)
                || ticks < 0 || ticks > DateTime.MaxValue.Ticks || !Guid.TryParse(parts[1], out var id))
            {
                return InvalidCursor;
            }

            (before, beforeId) = (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        }

        if (await players.Get(query.TenantId, query.PlayerId, ct) is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var from = StartOfDayUtc(query.From);
        var to = StartOfDayUtc(query.To.AddDays(1));
        var rows = await history.Page(query.TenantId, query.PlayerId, from, to, before, beforeId, limit + 1, ct);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? $"{items[^1].OccurredAt.UtcTicks}.{items[^1].Id}" : null;
        return new PlayerHistoryPage(items, next);
    }

    private static DateTimeOffset StartOfDayUtc(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), BusinessCalendar.TimeZone), TimeSpan.Zero);
}
