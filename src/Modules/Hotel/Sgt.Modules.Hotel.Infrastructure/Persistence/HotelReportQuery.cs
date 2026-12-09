using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

/// <summary>Otel rapor sorguları (Spec 070): salt-okuma, tenant kapsamlı, aralık başına sabit sayıda sorgu; kişisel veri dönmez.</summary>
internal sealed class HotelReportQuery(HotelDbContext db) : IHotelReportQuery
{
    private static DateOnly Local(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, BusinessCalendar.TimeZone).DateTime);

    public async Task<IReadOnlyList<HotelMovementRow>> Arrivals(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var cancelled = nameof(ReservationStatus.Cancelled);
        var rejected = nameof(ReservationStatus.Rejected);
        var rows = await Movements(tenantId, r => r.Arrival >= from && r.Arrival <= to && r.Status != cancelled && r.Status != rejected).OrderBy(x => x.R.Arrival).ThenBy(x => x.R.Id).ToListAsync(ct);
        return rows.Select(x => ToRow(x.R, x.TypeCode, x.RoomNumber, x.R.Arrival)).ToList();
    }

    public async Task<IReadOnlyList<HotelMovementRow>> Departures(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var checkedIn = nameof(ReservationStatus.CheckedIn);
        var checkedOut = nameof(ReservationStatus.CheckedOut);
        var instantFrom = BusinessDay.For(from).Start;
        var instantTo = BusinessDay.For(to).End;
        var rows = await Movements(tenantId, r => (r.Status == checkedIn || r.Status == checkedOut) && (
            (r.CheckedOutAt == null && r.Departure >= from && r.Departure <= to) || (r.CheckedOutAt != null && r.CheckedOutAt >= instantFrom && r.CheckedOutAt < instantTo)))
            .OrderBy(x => x.R.Departure).ThenBy(x => x.R.Id).ToListAsync(ct);
        return rows.Select(x => ToRow(x.R, x.TypeCode, x.RoomNumber, x.R.CheckedOutAt is { } out_ ? Local(out_) : x.R.Departure)).OrderBy(r => r.Date).ThenBy(r => r.ReservationNo, StringComparer.Ordinal).ToList();
    }

    public async Task<IReadOnlyList<HotelOccupancyRow>> Occupancy(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var outOfOrder = nameof(HousekeepingStatus.OutOfOrder);
        var rooms = await db.Rooms.AsNoTracking().CountAsync(r => r.TenantId == tenantId.Value && r.Active && r.Status != outOfOrder, ct);
        string[] stays = [nameof(ReservationStatus.CheckedIn), nameof(ReservationStatus.CheckedOut)];
        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && stays.Contains(r.Status) && r.CheckedInAt != null)
            .Select(r => new { r.Status, r.CheckedInAt, r.CheckedOutAt }).ToListAsync(ct);
        var spans = rows.Select(r => (Start: Local(r.CheckedInAt!.Value), End: r.CheckedOutAt is { } o ? Local(o) : DateOnly.MaxValue)).ToList();
        var result = new List<HotelOccupancyRow>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            result.Add(new HotelOccupancyRow(d, rooms, spans.Count(s => s.Start <= d && d < s.End)));
        }

        return result;
    }

    public async Task<IReadOnlyList<HotelRevenueRow>> Revenue(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var instantFrom = BusinessDay.For(from).Start;
        var instantTo = BusinessDay.For(to).End;
        string[] chargeKinds = [nameof(FolioEntryKind.RoomCharge), nameof(FolioEntryKind.FoodBeverage), nameof(FolioEntryKind.Spa), nameof(FolioEntryKind.MeetingRoom), nameof(FolioEntryKind.Laundry), nameof(FolioEntryKind.Other)];
        var rows = await db.FolioEntries.AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.At >= instantFrom && e.At < instantTo && chargeKinds.Contains(e.Kind))
            .Join(db.Folios.AsNoTracking(), e => new { e.TenantId, Id = e.FolioId }, f => new { f.TenantId, f.Id }, (e, f) => new { e.Kind, e.Direction, e.Amount, e.TaxRatePercent, e.At, f.Currency, e.Description })
            .ToListAsync(ct);
        var debit = nameof(EntryDirection.Debit);
        return rows
            .Select(e =>
            {
                var sign = e.Direction == debit ? 1 : -1;
                return (Date: Local(e.At), e.Kind, e.Currency, Gross: sign * e.Amount, Tax: sign * HotelRules.TaxOf(e.Amount, e.TaxRatePercent));
            })
            .GroupBy(e => (e.Date, e.Kind, e.Currency))
            .Select(g => new HotelRevenueRow(g.Key.Date, g.Key.Kind, g.Key.Currency, g.Sum(x => x.Gross), g.Sum(x => x.Tax)))
            .OrderBy(r => r.Date).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal).ToList();
    }

    public async Task<IReadOnlyList<HotelPickupRow>> Pickup(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var instantFrom = BusinessDay.For(from).Start;
        var instantTo = BusinessDay.For(to).End;
        var cancelled = nameof(ReservationStatus.Cancelled);
        var rejected = nameof(ReservationStatus.Rejected);
        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.CreatedAt >= instantFrom && r.CreatedAt < instantTo && r.Status != cancelled && r.Status != rejected)
            .Select(r => new { r.CreatedAt, r.Currency, r.Arrival, r.Departure, r.TotalAmount })
            .ToListAsync(ct);
        return rows
            .GroupBy(r => (Date: Local(r.CreatedAt), r.Currency))
            .Select(g => new HotelPickupRow(g.Key.Date, g.Key.Currency, g.Count(), g.Sum(r => r.Departure.DayNumber - r.Arrival.DayNumber), g.Sum(r => r.TotalAmount)))
            .OrderBy(r => r.BookingDate).ThenBy(r => r.Currency, StringComparer.Ordinal).ToList();
    }

    public async Task<IReadOnlyList<HotelDayEndRow>> DayEnds(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) =>
        (await db.NightAudits.AsNoTracking().Where(a => a.TenantId == tenantId.Value && a.BusinessDate >= from && a.BusinessDate <= to).OrderBy(a => a.BusinessDate).ToListAsync(ct))
        .Select(a => new HotelDayEndRow(a.BusinessDate, a.StaysProcessed, a.NightsPosted, a.NoShows, a.At)).ToList();

    // Süzgeç join'den ÖNCE rezervasyon satırına uygulanır (EF, kayıt tipi üzerinden süzmeyi çeviremez).
    private IQueryable<MovementJoin> Movements(TenantId tenantId, System.Linq.Expressions.Expression<Func<ReservationRow, bool>> filter) =>
        from r in db.Reservations.AsNoTracking().Where(filter)
        where r.TenantId == tenantId.Value
        join t in db.RoomTypes.AsNoTracking() on new { r.TenantId, Id = r.RoomTypeId } equals new { t.TenantId, t.Id }
        join room in db.Rooms.AsNoTracking() on new { r.TenantId, Id = r.RoomId } equals new { room.TenantId, Id = (Guid?)room.Id } into rooms
        from room in rooms.DefaultIfEmpty()
        select new MovementJoin { R = r, TypeCode = t.Code, RoomNumber = room == null ? null : room.Number };

    private static HotelMovementRow ToRow(ReservationRow r, string typeCode, string? roomNumber, DateOnly date) =>
        new(date, r.Id.ToString("N")[..8], typeCode, roomNumber, r.Status, r.Departure.DayNumber - r.Arrival.DayNumber, r.Adults, r.Source);

    // Üye-başlatıcılı sınıf: EF, kurucu bağımsız değişkenli kayıt üzerinden OrderBy/Where çeviremez.
    private sealed class MovementJoin
    {
        public required ReservationRow R { get; init; }

        public required string TypeCode { get; init; }

        public string? RoomNumber { get; init; }
    }
}
