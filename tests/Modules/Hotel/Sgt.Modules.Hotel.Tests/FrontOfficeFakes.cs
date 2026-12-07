using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

internal sealed class FakeFrontOffice : IFrontOfficeRepository
{
    public Dictionary<Guid, ReservationGuarantee> Guarantees { get; } = [];

    public List<ReservationLink> Links { get; } = [];

    public Task<ReservationGuarantee?> GetGuarantee(TenantId tenantId, Guid reservationId, CancellationToken ct) => Task.FromResult(Guarantees.GetValueOrDefault(reservationId));

    public void AddGuarantee(TenantId tenantId, ReservationGuarantee guarantee) => Guarantees[guarantee.ReservationId] = guarantee;

    public Task<IReadOnlyList<ReservationLink>> LinksOf(TenantId tenantId, Guid reservationId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ReservationLink>>(Links.Where(l => l.ReservationId == reservationId).ToList());

    public void AddLink(TenantId tenantId, ReservationLink link) => Links.Add(link);

    public Task<IReadOnlyList<Guid>> MembersOf(TenantId tenantId, LinkKind kind, Guid relatedId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>(Links.Where(l => l.Kind == kind && l.RelatedId == relatedId).Select(l => l.ReservationId).ToList());
}

internal sealed class FakeDoorLock : IDoorLockAdapter
{
    public List<string> Issued { get; } = [];

    public List<string> Cancelled { get; } = [];

    public bool Fail { get; set; }

    public Task<Result<string>> IssueKey(TenantId tenantId, string roomNumber, DateTimeOffset validFrom, DateTimeOffset validTo, CancellationToken ct)
    {
        if (Fail)
        {
            return Task.FromResult<Result<string>>(HotelErrors.KeyDeviceFailed);
        }

        var reference = $"FAKE-{roomNumber}-{Issued.Count}";
        Issued.Add(reference);
        return Task.FromResult(Result.Success(reference));
    }

    public Task<Result> CancelKey(TenantId tenantId, string vendorRef, CancellationToken ct)
    {
        if (Fail)
        {
            return Task.FromResult<Result>(HotelErrors.KeyDeviceFailed);
        }

        Cancelled.Add(vendorRef);
        return Task.FromResult(Result.Success());
    }
}

internal sealed class FakeKeys : IRoomKeyRepository
{
    public Dictionary<Guid, RoomKey> Items { get; } = [];

    public Task<RoomKey?> Get(TenantId tenantId, Guid keyId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(keyId));

    public void Add(RoomKey key) => Items[key.Id] = key;

    public Task<IReadOnlyList<RoomKey>> ListByReservation(TenantId tenantId, Guid reservationId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<RoomKey>>(Items.Values.Where(k => k.ReservationId == reservationId).ToList());
}

internal sealed class FakeBlocks(FakeFrontOffice office, FakeReservations reservations) : IGroupBlockRepository
{
    public Dictionary<Guid, GroupBlock> Items { get; } = [];

    public Task<GroupBlock?> Get(TenantId tenantId, Guid blockId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(blockId));

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => Task.FromResult(Items.Values.Any(b => b.Code == code));

    public void Add(GroupBlock block) => Items[block.Id] = block;

    public Task<IReadOnlyList<GroupBlock>> List(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<GroupBlock>>(Items.Values.ToList());

    private IEnumerable<Reservation> Members(Guid blockId) =>
        office.Links.Where(l => l.Kind == LinkKind.Block && l.RelatedId == blockId).Select(l => reservations.Items[l.ReservationId])
            .Where(r => r.Status is ReservationStatus.Requested or ReservationStatus.Approved or ReservationStatus.CheckedIn);

    public Task<int> PickedUp(TenantId tenantId, Guid blockId, Guid roomTypeId, CancellationToken ct) => Task.FromResult(Members(blockId).Count(r => r.RoomTypeId == roomTypeId));

    public Task<int> ActiveMembers(TenantId tenantId, Guid blockId, CancellationToken ct) => Task.FromResult(Members(blockId).Count());

    public Task<int> UnpickedRooms(TenantId tenantId, Guid roomTypeId, DateOnly from, DateOnly to, DateOnly today, Guid? excludeBlockId, CancellationToken ct) =>
        Task.FromResult(Items.Values.Where(b => b.HoldsRooms(today) && b.Arrival < to && b.Departure > from && b.Id != excludeBlockId)
            .Sum(b => Math.Max(0, (b.LineFor(roomTypeId)?.Rooms ?? 0) - Members(b.Id).Count(r => r.RoomTypeId == roomTypeId))));
}

internal sealed class FakePackages(FakeFrontOffice office) : IStayPackageRepository
{
    public Dictionary<Guid, StayPackage> Items { get; } = [];

    public Task<StayPackage?> Get(TenantId tenantId, Guid packageId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(packageId));

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => Task.FromResult(Items.Values.Any(p => p.Code == code));

    public void Add(StayPackage package) => Items[package.Id] = package;

    public Task<IReadOnlyList<StayPackage>> List(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<StayPackage>>(Items.Values.ToList());

    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<PackageComponent>>> ComponentsFor(TenantId tenantId, IReadOnlyCollection<Guid> reservationIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, IReadOnlyList<PackageComponent>>();
        foreach (var link in office.Links.Where(l => l.Kind == LinkKind.Package && reservationIds.Contains(l.ReservationId)))
        {
            result[link.ReservationId] = Items[link.RelatedId].Components;
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<PackageComponent>>>(result);
    }
}

internal sealed class FakeTasks : IHousekeepingTaskRepository
{
    public Dictionary<Guid, HousekeepingTask> Items { get; } = [];

    public Task<HousekeepingTask?> Get(TenantId tenantId, Guid taskId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(taskId));

    public void Add(HousekeepingTask task) => Items[task.Id] = task;

    public Task<IReadOnlyList<HousekeepingTask>> List(TenantId tenantId, HousekeepingTaskStatus? status, Guid? assignedTo, Guid? roomId, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<HousekeepingTask>>(Items.Values.Where(t => status is null || t.Status == status).Where(t => assignedTo is null || t.AssignedTo.Value == assignedTo)
            .Where(t => roomId is null || t.RoomId == roomId).OrderByDescending(t => t.CreatedAt).Take(take + 1).ToList());

    public Task<IReadOnlyDictionary<Guid, int>> OpenCountsByRoom(TenantId tenantId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(Items.Values.Where(t => t.IsOpen).GroupBy(t => t.RoomId).ToDictionary(g => g.Key, g => g.Count()));
}

internal sealed class FakeBoard(FakeReservations reservations) : IStayBoardQuery
{
    public Task<IReadOnlyList<InHouseRoom>> InHouse(TenantId tenantId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InHouseRoom>>(reservations.Items.Values.Where(r => r.Status == ReservationStatus.CheckedIn && r.RoomId is not null)
            .Select(r => new InHouseRoom(r.RoomId!.Value, r.Id, r.Arrival, r.Departure)).ToList());
}
