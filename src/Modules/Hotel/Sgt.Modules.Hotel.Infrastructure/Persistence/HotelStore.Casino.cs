using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class TrackedHotel
{
    public List<RoomCompGrant> NewGrants { get; } = [];

    public Dictionary<UnmatchedRoomCharge, UnmatchedChargeRow?> Unmatched { get; } = [];
}

internal sealed class HotelInbox(HotelDbContext db, IClock clock) : EfInbox<HotelDbContext>(db, clock), IHotelInbox;

internal sealed class RoomCompRepository(HotelDbContext db, TrackedHotel tracked) : IRoomCompRepository
{
    public Task<bool> Exists(TenantId tenantId, Guid compId, CancellationToken ct) =>
        db.RoomCompGrants.AsNoTracking().AnyAsync(g => g.TenantId == tenantId.Value && g.CompId == compId, ct);

    public void Add(RoomCompGrant grant) => tracked.NewGrants.Add(grant);

    public async Task LockPlayer(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var key = $"hotel.comp:{tenantId.Value:N}:{playerId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public async Task<decimal> Remaining(TenantId tenantId, Guid playerId, string currency, CancellationToken ct)
    {
        var granted = await db.RoomCompGrants.AsNoTracking().Where(g => g.TenantId == tenantId.Value && g.PlayerId == playerId && g.Currency == currency).SumAsync(g => (decimal?)g.Amount, ct) ?? 0m;
        var comp = nameof(FolioEntryKind.Comp);
        var credit = nameof(EntryDirection.Credit);
        var used = await db.FolioEntries.AsNoTracking()
            .Where(e => e.TenantId == tenantId.Value && e.PlayerId == playerId && e.Kind == comp)
            .Join(db.Folios.AsNoTracking().Where(f => f.Currency == currency), e => new { e.TenantId, Id = e.FolioId }, f => new { f.TenantId, f.Id }, (e, _) => e)
            .SumAsync(e => (decimal?)(e.Direction == credit ? e.Amount : -e.Amount), ct) ?? 0m;
        return granted - used;
    }
}

internal sealed class UnmatchedChargeRepository(HotelDbContext db, TrackedHotel tracked) : IUnmatchedChargeRepository
{
    public async Task<UnmatchedRoomCharge?> Get(TenantId tenantId, Guid paymentId, CancellationToken ct)
    {
        if (tracked.Unmatched.Keys.SingleOrDefault(c => c.TenantId == tenantId && c.Id == paymentId) is { } known)
        {
            return known;
        }

        var row = await db.UnmatchedCharges.SingleOrDefaultAsync(c => c.TenantId == tenantId.Value && c.PaymentId == paymentId, ct);
        if (row is null)
        {
            return null;
        }

        var charge = ToDomain(row);
        tracked.Unmatched[charge] = row;
        return charge;
    }

    public void Add(UnmatchedRoomCharge charge) => tracked.Unmatched[charge] = null;

    public async Task<IReadOnlyList<UnmatchedRoomCharge>> List(TenantId tenantId, UnmatchedStatus? status, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.UnmatchedCharges.AsNoTracking().Where(c => c.TenantId == tenantId.Value);
        if (status is { } s)
        {
            var name = s.ToString();
            query = query.Where(c => c.Status == name);
        }

        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(c => c.ReceivedAt < at || (c.ReceivedAt == at && c.PaymentId.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(c => c.ReceivedAt).ThenByDescending(c => c.PaymentId).Take(take + 1).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static UnmatchedRoomCharge ToDomain(UnmatchedChargeRow r) => UnmatchedRoomCharge.Restore(
        r.PaymentId, new TenantId(r.TenantId), r.TabId, r.RoomReference, r.Currency, r.Amount, r.Reason, Enum.Parse<UnmatchedStatus>(r.Status), r.ReceivedAt, r.AssignedReservationId,
        r.Note, new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId));
}

/// <summary>Casino tarafına oyuncunun şu anki konaklamasını verir (Spec 044 KK6). Oyuncu rezervasyona doğrudan veya bağlı misafir üzerinden bağlı olabilir.</summary>
internal sealed class HotelStayQuery(HotelDbContext db) : IHotelStayQuery
{
    public async Task<HotelStayDto?> CurrentStay(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var checkedIn = nameof(ReservationStatus.CheckedIn);
        var linkedGuests = db.Guests.AsNoTracking().Where(g => g.TenantId == tenantId.Value && g.PlayerId == playerId).Select(g => (Guid?)g.Id);
        var stay = await db.Reservations.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.Status == checkedIn && (r.PlayerId == playerId || (r.GuestId != null && linkedGuests.Contains(r.GuestId))))
            .Join(db.Rooms.AsNoTracking(), r => new { r.TenantId, Id = r.RoomId }, room => new { room.TenantId, Id = (Guid?)room.Id }, (r, room) => new { r.Id, room.Number, r.Arrival, r.Departure })
            .OrderByDescending(x => x.Arrival).FirstOrDefaultAsync(ct);
        return stay is null ? null : new HotelStayDto(stay.Id, stay.Number, stay.Arrival, stay.Departure);
    }
}

internal sealed partial class HotelUnitOfWork
{
    partial void SyncCasinoCore()
    {
        foreach (var grant in tracked.NewGrants)
        {
            db.RoomCompGrants.Add(new RoomCompGrantRow
            {
                TenantId = grant.TenantId.Value, CompId = grant.CompId, PlayerId = grant.PlayerId, Currency = grant.Amount.Currency, Amount = grant.Amount.Amount, GrantedAt = grant.GrantedAt,
            });
        }

        tracked.NewGrants.Clear();

        foreach (var (charge, existing) in tracked.Unmatched.ToList())
        {
            var row = existing ?? db.UnmatchedCharges.Add(new UnmatchedChargeRow
            {
                TenantId = charge.TenantId.Value, PaymentId = charge.Id, TabId = charge.TabId, RoomReference = charge.RoomReference, Currency = charge.Currency, Amount = charge.Amount,
                Reason = charge.Reason, ReceivedAt = charge.ReceivedAt, ActorId = charge.ReceivedAudit.Actor.Value, Terminal = charge.ReceivedAudit.Terminal,
                ReasonCode = charge.ReceivedAudit.Reason.Value, CorrelationId = charge.ReceivedAudit.CorrelationId,
            }).Entity;
            tracked.Unmatched[charge] = row;
            row.Status = charge.Status.ToString();
            row.AssignedReservationId = charge.AssignedReservationId;
            row.Note = charge.Note;
            if (charge.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(charge.TenantId, "UnmatchedCharge", charge.Id, charge.PendingChanges);

            // Spec 053: elle reddedilen (geçerli) kayıt için muhasebeye alacak kapanışı. Geçersiz kayıt (tutar 0, para birimi XXX) zaten tanınmamıştır.
            if (charge.PendingChanges.FirstOrDefault(c => c.Kind == "UnmatchedChargeRejected") is { } rejected && charge is { Status: UnmatchedStatus.Rejected, Amount: > 0 })
            {
                Add(new FbRoomChargeRejectedV1(
                    Guid.NewGuid(), rejected.Audit.CorrelationId, rejected.At, charge.TenantId, rejected.Audit, charge.TabId, charge.Id, charge.RoomReference, charge.Currency, charge.Amount));
            }

            charge.ClearPendingChanges();
        }
    }
}
