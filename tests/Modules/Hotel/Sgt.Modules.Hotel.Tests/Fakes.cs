using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

internal static class T
{
    public static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000c1"));
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 12, 4);

    public static AuditContext Audit(UserId? actor = null) => new(actor ?? UserId.New(), "FRONT-1", ReasonCode.Of("HOTEL"), Guid.NewGuid());
}

internal sealed class FixedClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = T.Now;
}

internal sealed class FakeUnitOfWork : IHotelUnitOfWork
{
    public int Commits { get; private set; }

    public Task Commit(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeRoomTypes : IRoomTypeRepository
{
    public Dictionary<Guid, RoomType> Items { get; } = [];

    public Task<RoomType?> Get(TenantId tenantId, Guid roomTypeId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(roomTypeId));

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => Task.FromResult(Items.Values.Any(t => t.Code == code));

    public void Add(RoomType roomType) => Items[roomType.Id] = roomType;

    public Task<IReadOnlyList<RoomType>> List(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<RoomType>>(Items.Values.ToList());
}

internal sealed class FakeRooms : IRoomRepository
{
    public Dictionary<Guid, Room> Items { get; } = [];

    public Task<Room?> Get(TenantId tenantId, Guid roomId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(roomId));

    public Task<bool> NumberExists(TenantId tenantId, string number, CancellationToken ct) => Task.FromResult(Items.Values.Any(r => r.Number == number));

    public void Add(Room room) => Items[room.Id] = room;

    public Task<IReadOnlyList<Room>> List(TenantId tenantId, Guid? roomTypeId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Room>>(Items.Values.Where(r => roomTypeId is null || r.RoomTypeId == roomTypeId).ToList());

    public Task<int> CountSellable(TenantId tenantId, Guid roomTypeId, CancellationToken ct) =>
        Task.FromResult(Items.Values.Count(r => r.RoomTypeId == roomTypeId && r.Status != HousekeepingStatus.OutOfOrder));
}

internal sealed class FakeGuests : IGuestRepository
{
    public Dictionary<Guid, Guest> Items { get; } = [];

    public Task<Guest?> Get(TenantId tenantId, Guid guestId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(guestId));

    public Task<bool> DocumentTaken(TenantId tenantId, GuestDocumentType type, string number, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(g => g.DocumentType == type && g.DocumentNumber == number));

    public void Add(Guest guest) => Items[guest.Id] = guest;

    public Task<IReadOnlyList<Guest>> Search(TenantId tenantId, string term, GuestCursor? after, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guest>>(Items.Values.Where(g => g.DocumentNumber == term || g.LastName.StartsWith(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(g => g.LastName, StringComparer.Ordinal).ThenBy(g => g.FirstName, StringComparer.Ordinal).ThenBy(g => g.Id)
            .Where(g => after is null || string.CompareOrdinal(g.LastName, after.LastName) > 0
                || (g.LastName == after.LastName && (string.CompareOrdinal(g.FirstName, after.FirstName) > 0 || (g.FirstName == after.FirstName && g.Id.CompareTo(after.Id) > 0))))
            .Take(take).ToList());

    public Task<Guest?> FindByPlayer(TenantId tenantId, Guid playerId, CancellationToken ct) => Task.FromResult(Items.Values.FirstOrDefault(g => g.PlayerId == playerId));
}

internal sealed class FakeReservations : IReservationRepository
{
    public Task<Reservation?> InHouseByRoomNumber(TenantId tenantId, string roomNumber, CancellationToken ct) => Task.FromResult<Reservation?>(null);

    public Dictionary<Guid, Reservation> Items { get; } = [];

    public List<Guid> Locked { get; } = [];

    public Task<Reservation?> Get(TenantId tenantId, Guid reservationId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(reservationId));

    public void Add(Reservation reservation) => Items[reservation.Id] = reservation;

    public Task<IReadOnlyList<(DateOnly Arrival, DateOnly Departure)>> ActiveStays(TenantId tenantId, Guid roomTypeId, DateOnly from, DateOnly to, Guid? excludeId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<(DateOnly, DateOnly)>>(Items.Values
            .Where(r => r.RoomTypeId == roomTypeId && r.OccupiesInventory && r.Id != excludeId && r.Arrival < to && r.Departure > from)
            .Select(r => (r.Arrival, r.Departure)).ToList());

    public Task<Reservation?> OccupantOf(TenantId tenantId, Guid roomId, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(r => r.RoomId == roomId && r.Status == ReservationStatus.CheckedIn));

    public Task LockRoomType(TenantId tenantId, Guid roomTypeId, CancellationToken ct)
    {
        Locked.Add(roomTypeId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Reservation>> List(TenantId tenantId, ReservationPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Reservation>>(Items.Values
            .Where(r => page.Status is null || r.Status == page.Status)
            .Where(r => page.PlayerId is null || r.PlayerId == page.PlayerId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(page.Take + 1).ToList());
}

internal sealed class FakeFolios : IFolioRepository
{
    public Dictionary<Guid, Folio> Items { get; } = [];

    public Task<Folio?> Get(TenantId tenantId, Guid folioId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(folioId));

    public void Add(Folio folio) => Items[folio.Id] = folio;

    public Task<Guid?> FolioOfSource(TenantId tenantId, Guid sourceId, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(f => f.FindBySource(sourceId) is not null)?.Id);

}

internal sealed class FakeTax : ITaxSettingsRepository
{
    public Dictionary<Guid, TaxRateProposal> Items { get; } = [];

    public Task<decimal> CurrentDefault(TenantId tenantId, CancellationToken ct) =>
        Task.FromResult(Items.Values.Where(p => p.Decision.Status == DecisionStatus.Approved).OrderByDescending(p => p.Decision.DecidedAt).Select(p => p.RatePercent).FirstOrDefault());

    public Task<TaxRateProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(proposalId));

    public void Add(TaxRateProposal proposal) => Items[proposal.Id] = proposal;

    public Task<IReadOnlyList<TaxRateProposal>> ListProposals(TenantId tenantId, DateTimeOffset? before, Guid? beforeId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TaxRateProposal>>(Items.Values.OrderByDescending(p => p.ProposedAt).ThenByDescending(p => p.Id)
            .Where(p => before is null || p.ProposedAt < before || (p.ProposedAt == before && p.Id.CompareTo(beforeId!.Value) < 0)).Take(take).ToList());
}

internal sealed class FakeRates : Sgt.Modules.Configuration.Contracts.IExchangeRateQuery
{
    public Dictionary<string, (decimal Buy, decimal Sell)> Rates { get; } = [];

    public Task<Sgt.Modules.Configuration.Contracts.ExchangeRateDto?> RateAt(TenantId tenantId, string currency, DateTimeOffset at, CancellationToken ct) =>
        Task.FromResult(Rates.TryGetValue(currency, out var r) ? new Sgt.Modules.Configuration.Contracts.ExchangeRateDto(currency, r.Buy, r.Sell, at) : null);
}

internal sealed class FakeCompGuard : IRoomCompGuard
{
    public Result Outcome { get; set; } = HotelErrors.CompInsufficient;

    public Task<Result> Check(TenantId tenantId, Guid playerId, Money amount, CancellationToken ct) => Task.FromResult(Outcome);
}

internal sealed class FakeDocumentMatch : Sgt.Modules.CasinoPlayer.Contracts.IPlayerDocumentMatchQuery
{
    public bool Outcome { get; set; }

    public Task<bool> Matches(TenantId tenantId, Guid playerId, string documentNumber, CancellationToken ct) => Task.FromResult(Outcome);
}
