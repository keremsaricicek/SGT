using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class TrackedHotel
{
    public Dictionary<RoomType, RoomTypeRow?> RoomTypes { get; } = [];

    public Dictionary<Room, RoomRow?> Rooms { get; } = [];

    public Dictionary<Guest, GuestRow?> Guests { get; } = [];

    public Dictionary<GuestAnonymization, GuestAnonymizationRow?> GuestAnonymizations { get; } = [];

    public Dictionary<Reservation, ReservationRow?> Reservations { get; } = [];
}

internal sealed class RoomTypeRepository(HotelDbContext db, TrackedHotel tracked) : IRoomTypeRepository
{
    public async Task<RoomType?> Get(TenantId tenantId, Guid roomTypeId, CancellationToken ct)
    {
        if (tracked.RoomTypes.Keys.SingleOrDefault(t => t.TenantId == tenantId && t.Id == roomTypeId) is { } known)
        {
            return known;
        }

        var row = await db.RoomTypes.AsNoTracking().SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Id == roomTypeId, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<RoomType?> GetForUpdate(TenantId tenantId, Guid roomTypeId, CancellationToken ct)
    {
        if (tracked.RoomTypes.Keys.SingleOrDefault(t => t.TenantId == tenantId && t.Id == roomTypeId) is { } known)
        {
            return known;
        }

        var row = await db.RoomTypes.SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Id == roomTypeId, ct);
        if (row is null)
        {
            return null;
        }

        var type = ToDomain(row);
        tracked.RoomTypes[type] = row;
        return type;
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => db.RoomTypes.AnyAsync(t => t.TenantId == tenantId.Value && t.Code == code, ct);

    public void Add(RoomType roomType) => tracked.RoomTypes[roomType] = null;

    public async Task<IReadOnlyList<RoomType>> List(TenantId tenantId, CancellationToken ct) =>
        (await db.RoomTypes.AsNoTracking().Where(t => t.TenantId == tenantId.Value).OrderBy(t => t.Code).ToListAsync(ct)).Select(ToDomain).ToList();

    private static RoomType ToDomain(RoomTypeRow r) =>
        RoomType.Restore(r.Id, new TenantId(r.TenantId), r.Code, r.Name, r.MaxOccupancy, Money.Of(r.NightlyRate, r.Currency), r.TaxRatePercent, r.Active);
}

internal sealed class RoomRepository(HotelDbContext db, TrackedHotel tracked) : IRoomRepository
{
    public async Task<Room?> Get(TenantId tenantId, Guid roomId, CancellationToken ct)
    {
        if (tracked.Rooms.Keys.SingleOrDefault(r => r.TenantId == tenantId && r.Id == roomId) is { } known)
        {
            return known;
        }

        var row = await db.Rooms.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == roomId, ct);
        if (row is null)
        {
            return null;
        }

        var room = ToDomain(row);
        tracked.Rooms[room] = row;
        return room;
    }

    public Task<bool> NumberExists(TenantId tenantId, string number, CancellationToken ct) => db.Rooms.AnyAsync(r => r.TenantId == tenantId.Value && r.Number == number, ct);

    public Task<bool> NumberTaken(TenantId tenantId, string number, Guid excludeId, CancellationToken ct) =>
        db.Rooms.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.Number == number && r.Id != excludeId, ct);

    public void Add(Room room) => tracked.Rooms[room] = null;

    public async Task<IReadOnlyList<Room>> List(TenantId tenantId, Guid? roomTypeId, CancellationToken ct)
    {
        var query = db.Rooms.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (roomTypeId is { } type)
        {
            query = query.Where(r => r.RoomTypeId == type);
        }

        return (await query.OrderBy(r => r.Number).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    public Task<int> CountSellable(TenantId tenantId, Guid roomTypeId, CancellationToken ct)
    {
        var outOfOrder = nameof(HousekeepingStatus.OutOfOrder);
        return db.Rooms.CountAsync(r => r.TenantId == tenantId.Value && r.RoomTypeId == roomTypeId && r.Active && r.Status != outOfOrder, ct);
    }

    internal static Room ToDomain(RoomRow r) =>
        Room.Restore(r.Id, new TenantId(r.TenantId), r.Number, r.Floor, r.RoomTypeId, Enum.Parse<HousekeepingStatus>(r.Status), r.StatusBy is { } by ? new UserId(by) : null, r.Active);
}

internal sealed class GuestRepository(HotelDbContext db, TrackedHotel tracked, IPersonalDataProtector protector) : IGuestRepository
{
    public async Task<Guest?> Get(TenantId tenantId, Guid guestId, CancellationToken ct)
    {
        if (tracked.Guests.Keys.SingleOrDefault(g => g.TenantId == tenantId && g.Id == guestId) is { } known)
        {
            return known;
        }

        var row = await db.Guests.SingleOrDefaultAsync(g => g.TenantId == tenantId.Value && g.Id == guestId, ct);
        if (row is null)
        {
            return null;
        }

        var guest = ToDomain(row);
        tracked.Guests[guest] = row;
        return guest;
    }

    public Task<bool> DocumentTaken(TenantId tenantId, GuestDocumentType type, string number, CancellationToken ct)
    {
        var index = Index(type, number);
        return db.Guests.AnyAsync(g => g.TenantId == tenantId.Value && g.DocumentIndex == index, ct);
    }

    public void Add(Guest guest) => tracked.Guests[guest] = null;

    public async Task<IReadOnlyList<Guest>> Search(TenantId tenantId, string term, GuestCursor? after, int take, CancellationToken ct)
    {
        var indexes = Enum.GetValues<GuestDocumentType>().Select(t => Index(t, term)).ToList();
        // Önek araması lower(kolon) text_pattern_ops ifade indeksini kullanır (migration: ix_guests_last_name_prefix / ix_guests_first_name_prefix); ILike btree'yi kullanamazdı.
        var pattern = Escape(term.ToLowerInvariant()) + "%";
#pragma warning disable CA1304, CA1311 // ToLower() burada SQL lower()'a çevrilir (ifade indeksiyle birebir); ToLowerInvariant Npgsql'de çevrilmez, kültür C# tarafında çalışmaz.
        var query = db.Guests.AsNoTracking()
            .Where(g => g.TenantId == tenantId.Value
                && (indexes.Contains(g.DocumentIndex) || EF.Functions.Like(g.LastName.ToLower(), pattern, "\\") || EF.Functions.Like(g.FirstName.ToLower(), pattern, "\\")));
#pragma warning restore CA1304, CA1311
        if (after is { } c)
        {
            query = query.Where(g => g.LastName.CompareTo(c.LastName) > 0
                || (g.LastName == c.LastName && (g.FirstName.CompareTo(c.FirstName) > 0 || (g.FirstName == c.FirstName && g.Id.CompareTo(c.Id) > 0))));
        }

        var rows = await query.OrderBy(g => g.LastName).ThenBy(g => g.FirstName).ThenBy(g => g.Id).Take(take).ToListAsync(ct);
        return rows.Select(ToDomain).ToList();
    }

    public async Task<Guest?> FindByPlayer(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var row = await db.Guests.AsNoTracking().SingleOrDefaultAsync(g => g.TenantId == tenantId.Value && g.PlayerId == playerId, ct);
        return row is null ? null : ToDomain(row);
    }

    internal string Index(GuestDocumentType type, string number) => protector.BlindIndex($"{type}:{number.Trim()}");

    private static string Escape(string term) => term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    private Guest ToDomain(GuestRow r) => Guest.Restore(
        r.Id, new TenantId(r.TenantId), r.FirstName, r.LastName, r.Nationality, r.BirthDate, Enum.Parse<GuestDocumentType>(r.DocumentType), protector.Unprotect(r.DocumentCipher),
        r.PhoneCipher is null ? null : protector.Unprotect(r.PhoneCipher), r.PlayerId, r.AnonymizedAt,
        Enum.Parse<GuestVipLevel>(r.VipLevel), r.PreferencesCipher is null ? null : protector.Unprotect(r.PreferencesCipher), r.NotesCipher is null ? null : protector.Unprotect(r.NotesCipher));
}

internal sealed class GuestAnonymizationRepository(HotelDbContext db, TrackedHotel tracked) : IGuestAnonymizationRepository
{
    public async Task<GuestAnonymization?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        if (tracked.GuestAnonymizations.Keys.SingleOrDefault(r => r.TenantId == tenantId && r.Id == id) is { } known)
        {
            return known;
        }

        var row = await db.GuestAnonymizations.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        var request = ToDomain(row);
        tracked.GuestAnonymizations[request] = row;
        return request;
    }

    public async Task<bool> HasPending(TenantId tenantId, Guid guestId, CancellationToken ct)
    {
        var pending = DecisionStatus.Pending.ToString();
        return tracked.GuestAnonymizations.Keys.Any(r => r.TenantId == tenantId && r.GuestId == guestId && r.Decision.Status == DecisionStatus.Pending)
            || await db.GuestAnonymizations.AnyAsync(r => r.TenantId == tenantId.Value && r.GuestId == guestId && r.Status == pending, ct);
    }

    public void Add(GuestAnonymization request) => tracked.GuestAnonymizations[request] = null;

    public async Task<IReadOnlyList<GuestAnonymization>> ListForGuest(TenantId tenantId, Guid guestId, CancellationToken ct) =>
        (await db.GuestAnonymizations.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.GuestId == guestId).OrderBy(r => r.RequestedAt).ThenBy(r => r.Id).ToListAsync(ct))
        .Select(ToDomain).ToList();

    private static GuestAnonymization ToDomain(GuestAnonymizationRow r) => GuestAnonymization.Restore(
        r.Id, new TenantId(r.TenantId), r.GuestId,
        FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } d ? new UserId(d) : null, r.DecidedAt), r.RequestedAt);
}

internal sealed class ReservationRepository(HotelDbContext db, TrackedHotel tracked) : IReservationRepository
{
    public async Task<Reservation?> Get(TenantId tenantId, Guid reservationId, CancellationToken ct)
    {
        if (tracked.Reservations.Keys.SingleOrDefault(r => r.TenantId == tenantId && r.Id == reservationId) is { } known)
        {
            return known;
        }

        var row = await db.Reservations.Include(r => r.Nights).SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == reservationId, ct);
        if (row is null)
        {
            return null;
        }

        var reservation = ToDomain(row);
        tracked.Reservations[reservation] = row;
        return reservation;
    }

    public void Add(Reservation reservation) => tracked.Reservations[reservation] = null;

    public async Task<IReadOnlyList<(DateOnly Arrival, DateOnly Departure)>> ActiveStays(
        TenantId tenantId, Guid roomTypeId, DateOnly from, DateOnly to, Guid? excludeId, CancellationToken ct)
    {
        var approved = nameof(ReservationStatus.Approved);
        var checkedIn = nameof(ReservationStatus.CheckedIn);
        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.RoomTypeId == roomTypeId && (r.Status == approved || r.Status == checkedIn)
                && r.Arrival < to && r.Departure > from && (excludeId == null || r.Id != excludeId))
            .Select(r => new { r.Arrival, r.Departure })
            .ToListAsync(ct);
        return rows.Select(r => (r.Arrival, r.Departure)).ToList();
    }

    public async Task<Reservation?> OccupantOf(TenantId tenantId, Guid roomId, CancellationToken ct)
    {
        var checkedIn = nameof(ReservationStatus.CheckedIn);
        var row = await db.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.RoomId == roomId && r.Status == checkedIn, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<Reservation?> InHouseByRoomNumber(TenantId tenantId, string roomNumber, CancellationToken ct)
    {
        var pattern = (roomNumber ?? string.Empty).Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        if (pattern.Length == 0)
        {
            return null;
        }

        var checkedIn = nameof(ReservationStatus.CheckedIn);
        var row = await db.Reservations.AsNoTracking()
            .Join(db.Rooms, r => new { r.TenantId, Id = r.RoomId }, room => new { room.TenantId, Id = (Guid?)room.Id }, (r, room) => new { r, room.Number })
            .Where(x => x.r.TenantId == tenantId.Value && x.r.Status == checkedIn && EF.Functions.ILike(x.Number, pattern, "\\"))
            .Select(x => x.r).FirstOrDefaultAsync(ct);
        return row is null ? null : await Get(tenantId, row.Id, ct);
    }

    public async Task<bool> HasOpenStays(TenantId tenantId, Guid roomTypeId, DateOnly today, CancellationToken ct)
    {
        string[] open = [nameof(ReservationStatus.Requested), nameof(ReservationStatus.Approved), nameof(ReservationStatus.CheckedIn)];
        return await db.Reservations.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.RoomTypeId == roomTypeId && open.Contains(r.Status) && r.Departure > today, ct);
    }

    public async Task<IReadOnlyList<Reservation>> InHouseForAudit(TenantId tenantId, DateOnly businessDate, Guid? afterId, int take, CancellationToken ct)
    {
        var checkedIn = nameof(ReservationStatus.CheckedIn);
        var query = db.Reservations.Include(r => r.Nights).Where(r => r.TenantId == tenantId.Value && r.Status == checkedIn && r.Arrival <= businessDate);
        if (afterId is { } after)
        {
            query = query.Where(r => r.Id.CompareTo(after) > 0);
        }

        return Track(await query.OrderBy(r => r.Id).Take(take).ToListAsync(ct));
    }

    public async Task<IReadOnlyList<Reservation>> MissedArrivals(TenantId tenantId, DateOnly businessDate, int take, CancellationToken ct)
    {
        var approved = nameof(ReservationStatus.Approved);
        return Track(await db.Reservations.Where(r => r.TenantId == tenantId.Value && r.Status == approved && r.Arrival <= businessDate).OrderBy(r => r.Id).Take(take).ToListAsync(ct));
    }

    private List<Reservation> Track(List<ReservationRow> rows)
    {
        var list = new List<Reservation>(rows.Count);
        foreach (var row in rows)
        {
            var known = tracked.Reservations.Keys.SingleOrDefault(r => r.TenantId.Value == row.TenantId && r.Id == row.Id);
            if (known is null)
            {
                known = ToDomain(row);
                tracked.Reservations[known] = row;
            }

            list.Add(known);
        }

        return list;
    }

    public async Task LockRoomType(TenantId tenantId, Guid roomTypeId, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var key = $"hotel.roomtype:{tenantId.Value:N}:{roomTypeId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public async Task<IReadOnlyList<Reservation>> List(TenantId tenantId, ReservationPageRequest page, CancellationToken ct)
    {
        var query = db.Reservations.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.RoomTypeId is { } type)
        {
            query = query.Where(r => r.RoomTypeId == type);
        }

        if (page.ArrivalFrom is { } from)
        {
            query = query.Where(r => r.Arrival >= from);
        }

        if (page.ArrivalTo is { } to)
        {
            query = query.Where(r => r.Arrival <= to);
        }

        if (page.PlayerId is { } player)
        {
            var linkedGuests = db.Guests.AsNoTracking().Where(g => g.TenantId == tenantId.Value && g.PlayerId == player).Select(g => (Guid?)g.Id);
            query = query.Where(r => r.PlayerId == player || (r.GuestId != null && linkedGuests.Contains(r.GuestId)));
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.CreatedAt < at || (r.CreatedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(page.Take + 1).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    internal static Reservation ToDomain(ReservationRow r) => Reservation.Restore(
        r.Id, new TenantId(r.TenantId), r.RoomTypeId, r.Arrival, r.Departure, r.Adults, Money.Of(r.NightlyRate, r.Currency), r.TaxRatePercent,
        Enum.Parse<ReservationSource>(r.Source), Enum.Parse<ReservationStatus>(r.Status), new UserId(r.RequestedBy), r.CreatedAt, r.GuestId, r.PlayerId, r.RoomId,
        r.DecisionStatus is { } d
            ? FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(d), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt)
            : null,
        r.CheckedInAt, r.CheckedOutAt, r.RatePlanId, r.TotalAmount, r.Nights.Select(n => new NightRate(n.Night, n.Amount)).OrderBy(n => n.Night));
}

internal sealed partial class HotelUnitOfWork
{
    private void SyncSetup()
    {
        foreach (var (type, existing) in tracked.RoomTypes.ToList())
        {
            if (existing is null)
            {
                db.RoomTypes.Add(new RoomTypeRow
                {
                    TenantId = type.TenantId.Value, Id = type.Id, Code = type.Code, Name = type.Name, MaxOccupancy = type.MaxOccupancy, Currency = type.NightlyRate.Currency,
                    NightlyRate = type.NightlyRate.Amount, TaxRatePercent = type.TaxRatePercent, Active = type.Active,
                });
            }
            else if (type.PendingChanges.Count > 0)
            {
                (existing.Name, existing.MaxOccupancy, existing.Active) = (type.Name, type.MaxOccupancy, type.Active);
                existing.Touch++;
            }

            PublishChanges(type.TenantId, "RoomType", type.Id, type.PendingChanges);
            type.ClearPendingChanges();
        }

        tracked.RoomTypes.Clear();

        foreach (var (room, existing) in tracked.Rooms.ToList())
        {
            var row = existing ?? db.Rooms.Add(new RoomRow { TenantId = room.TenantId.Value, Id = room.Id, Number = room.Number, Floor = room.Floor, RoomTypeId = room.RoomTypeId }).Entity;
            tracked.Rooms[room] = row;
            (row.Number, row.Floor, row.Active) = (room.Number, room.Floor, room.Active);
            row.Status = room.Status.ToString();
            row.StatusBy = room.StatusBy?.Value;
            if (room.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(room.TenantId, "Room", room.Id, room.PendingChanges);
            room.ClearPendingChanges();
        }

        foreach (var (guest, existing) in tracked.Guests.ToList())
        {
            var row = existing ?? db.Guests.Add(new GuestRow
            {
                TenantId = guest.TenantId.Value, Id = guest.Id, FirstName = guest.FirstName, LastName = guest.LastName, Nationality = guest.Nationality, BirthDate = guest.BirthDate,
                DocumentType = guest.DocumentType.ToString(), DocumentCipher = protector.Protect(guest.DocumentNumber),
                DocumentIndex = protector.BlindIndex($"{guest.DocumentType}:{guest.DocumentNumber}"), PhoneCipher = guest.Phone is null ? null : protector.Protect(guest.Phone),
            }).Entity;
            tracked.Guests[guest] = row;
            row.PlayerId = guest.PlayerId;
            row.VipLevel = guest.VipLevel.ToString();
            row.PreferencesCipher = guest.Preferences is null ? null : (row.PreferencesCipher is not null && protector.Unprotect(row.PreferencesCipher) == guest.Preferences ? row.PreferencesCipher : protector.Protect(guest.Preferences));
            row.NotesCipher = guest.Notes is null ? null : (row.NotesCipher is not null && protector.Unprotect(row.NotesCipher) == guest.Notes ? row.NotesCipher : protector.Protect(guest.Notes));
            if (guest.IsAnonymized && row.AnonymizedAt is null)
            {
                // Spec 054: tek denetimli yol; tetikleyici yalnız bu değişime izin verir.
                (row.FirstName, row.LastName, row.BirthDate, row.PhoneCipher) = (guest.FirstName, guest.LastName, null, null);
                row.DocumentCipher = protector.Protect(guest.DocumentNumber);
                row.DocumentIndex = protector.BlindIndex($"{guest.DocumentType}:{guest.DocumentNumber}");
                row.AnonymizedAt = guest.AnonymizedAt;
            }

            if (guest.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(guest.TenantId, "Guest", guest.Id, guest.PendingChanges);
            guest.ClearPendingChanges();
        }

        foreach (var (request, existing) in tracked.GuestAnonymizations.ToList())
        {
            var first = request.PendingChanges.Count > 0 ? request.PendingChanges[0].Audit : null;
            var row = existing ?? db.GuestAnonymizations.Add(new GuestAnonymizationRow
            {
                TenantId = request.TenantId.Value, Id = request.Id, GuestId = request.GuestId, RequestedBy = request.Decision.RequestedBy.Value, RequestedAt = request.RequestedAt,
                RequestTerminal = first?.Terminal ?? string.Empty, RequestReasonCode = first?.Reason.Value ?? string.Empty, RequestCorrelationId = first?.CorrelationId ?? Guid.Empty,
            }).Entity;
            tracked.GuestAnonymizations[request] = row;
            row.Status = request.Decision.Status.ToString();
            row.DecidedBy = request.Decision.DecidedBy?.Value;
            row.DecidedAt = request.Decision.DecidedAt;
            (row.DecisionTerminal, row.DecisionReasonCode, row.DecisionCorrelationId) = (request.DecisionAudit?.Terminal, request.DecisionAudit?.Reason.Value, request.DecisionAudit?.CorrelationId);
            PublishChanges(request.TenantId, "Guest", request.Id, request.PendingChanges);
            request.ClearPendingChanges();
        }
    }

    private void SyncReservations()
    {
        foreach (var (reservation, existing) in tracked.Reservations.ToList())
        {
            var first = reservation.PendingChanges.Count > 0 ? reservation.PendingChanges[0].Audit : null;
            var row = existing ?? db.Reservations.Add(new ReservationRow
            {
                TenantId = reservation.TenantId.Value, Id = reservation.Id, RoomTypeId = reservation.RoomTypeId, Arrival = reservation.Arrival, Departure = reservation.Departure,
                Adults = reservation.Adults, Currency = reservation.Currency, NightlyRate = reservation.NightlyRate.Amount, TaxRatePercent = reservation.TaxRatePercent,
                RatePlanId = reservation.RatePlanId, TotalAmount = reservation.TotalAmount,
                Nights = reservation.NightRates.Select(n => new ReservationNightRow { TenantId = reservation.TenantId.Value, ReservationId = reservation.Id, Night = n.Night, Amount = n.Amount }).ToList(),
                Source = reservation.Source.ToString(), RequestedBy = reservation.RequestedBy.Value, CreatedAt = reservation.CreatedAt,
                CreateTerminal = first?.Terminal ?? string.Empty, CreateReasonCode = first?.Reason.Value ?? string.Empty, CreateCorrelationId = first?.CorrelationId ?? Guid.Empty,
            }).Entity;
            tracked.Reservations[reservation] = row;
            row.Status = reservation.Status.ToString();
            row.GuestId = reservation.GuestId;
            row.PlayerId = reservation.PlayerId;
            row.RoomId = reservation.RoomId;
            row.CheckedInAt = reservation.CheckedInAt;
            row.CheckedOutAt = reservation.CheckedOutAt;
            if (reservation.Decision is { } decision)
            {
                row.DecisionStatus = decision.Status.ToString();
                row.DecidedBy = decision.DecidedBy?.Value;
                row.DecidedAt = decision.DecidedAt;
                var decided = reservation.PendingChanges.LastOrDefault(c => c.Kind is "Approved" or "Rejected");
                if (decided is not null)
                {
                    (row.DecisionTerminal, row.DecisionReasonCode, row.DecisionCorrelationId) = (decided.Audit.Terminal, decided.Audit.Reason.Value, decided.Audit.CorrelationId);
                }
            }

            if (reservation.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            foreach (var c in reservation.PendingChanges)
            {
                Add(new HotelReservationChangedV1(
                    c.Id, c.Audit.CorrelationId, c.At, reservation.TenantId, c.Audit, reservation.Id, c.Kind, reservation.Status.ToString(), reservation.Source.ToString(),
                    reservation.PlayerId, reservation.GuestId, reservation.Arrival, reservation.Departure, c.Detail));
            }

            reservation.ClearPendingChanges();
        }
    }

    private void PublishChanges(TenantId tenantId, string subject, Guid subjectId, IReadOnlyList<HotelChange> changes)
    {
        foreach (var c in changes)
        {
            Add(new HotelChangedV1(c.Id, c.Audit.CorrelationId, c.At, tenantId, c.Audit, subject, subjectId, c.Kind, c.Detail));
        }
    }

    partial void SyncFoliosCore();

    private void SyncFolios() => SyncFoliosCore();

    partial void SyncOperationsCore();

    private void SyncOperations() => SyncOperationsCore();

    partial void SyncCasinoCore();

    private void SyncCasino() => SyncCasinoCore();
}
