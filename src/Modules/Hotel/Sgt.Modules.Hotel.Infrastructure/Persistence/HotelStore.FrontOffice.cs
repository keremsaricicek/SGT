using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class TrackedHotel
{
    public List<(TenantId Tenant, ReservationGuarantee Guarantee)> NewGuarantees { get; } = [];

    public List<(TenantId Tenant, ReservationLink Link)> NewLinks { get; } = [];

    public Dictionary<RoomKey, RoomKeyRow?> Keys { get; } = [];

    public Dictionary<GroupBlock, GroupBlockRow?> Blocks { get; } = [];

    public Dictionary<StayPackage, StayPackageRow?> Packages { get; } = [];

    public Dictionary<HousekeepingTask, HousekeepingTaskRow?> Tasks { get; } = [];
}

internal static class FrontOfficeAudit
{
    public static AuditContext Of(Guid actor, string terminal, string reason, Guid correlation) => new(new UserId(actor), terminal, ReasonCode.Of(reason), correlation);
}

internal sealed class FrontOfficeRepository(HotelDbContext db, TrackedHotel tracked) : IFrontOfficeRepository
{
    private static readonly string[] ActiveStatuses = [nameof(ReservationStatus.Requested), nameof(ReservationStatus.Approved), nameof(ReservationStatus.CheckedIn)];

    public async Task<ReservationGuarantee?> GetGuarantee(TenantId tenantId, Guid reservationId, CancellationToken ct)
    {
        if (tracked.NewGuarantees.FirstOrDefault(g => g.Tenant == tenantId && g.Guarantee.ReservationId == reservationId) is { Guarantee: not null } known)
        {
            return known.Guarantee;
        }

        var row = await db.Guarantees.AsNoTracking().SingleOrDefaultAsync(g => g.TenantId == tenantId.Value && g.ReservationId == reservationId, ct);
        return row is null
            ? null
            : new ReservationGuarantee(row.ReservationId, Enum.Parse<GuaranteeKind>(row.Kind), row.DepositAmount, FrontOfficeAudit.Of(row.ActorId, row.Terminal, row.ReasonCode, row.CorrelationId), row.At);
    }

    public void AddGuarantee(TenantId tenantId, ReservationGuarantee guarantee) => tracked.NewGuarantees.Add((tenantId, guarantee));

    public async Task<IReadOnlyList<ReservationLink>> LinksOf(TenantId tenantId, Guid reservationId, CancellationToken ct)
    {
        var rows = await db.ReservationLinks.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.ReservationId == reservationId).ToListAsync(ct);
        var result = rows.Select(ToDomain).ToList();
        result.AddRange(tracked.NewLinks.Where(l => l.Tenant == tenantId && l.Link.ReservationId == reservationId).Select(l => l.Link));
        return result;
    }

    public void AddLink(TenantId tenantId, ReservationLink link) => tracked.NewLinks.Add((tenantId, link));

    public async Task<IReadOnlyList<Guid>> MembersOf(TenantId tenantId, LinkKind kind, Guid relatedId, CancellationToken ct)
    {
        var name = kind.ToString();
        var ids = await db.ReservationLinks.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.Kind == name && l.RelatedId == relatedId).Select(l => l.ReservationId).ToListAsync(ct);
        ids.AddRange(tracked.NewLinks.Where(l => l.Tenant == tenantId && l.Link.Kind == kind && l.Link.RelatedId == relatedId).Select(l => l.Link.ReservationId));
        return ids;
    }

    private static ReservationLink ToDomain(ReservationLinkRow r) =>
        new(r.ReservationId, Enum.Parse<LinkKind>(r.Kind), r.RelatedId, FrontOfficeAudit.Of(r.ActorId, r.Terminal, r.ReasonCode, r.CorrelationId), r.At);

    internal static string[] Active => ActiveStatuses;
}

internal sealed class RoomKeyRepository(HotelDbContext db, TrackedHotel tracked) : IRoomKeyRepository
{
    public async Task<RoomKey?> Get(TenantId tenantId, Guid keyId, CancellationToken ct)
    {
        if (tracked.Keys.Keys.SingleOrDefault(k => k.TenantId == tenantId && k.Id == keyId) is { } known)
        {
            return known;
        }

        var row = await db.RoomKeys.SingleOrDefaultAsync(k => k.TenantId == tenantId.Value && k.Id == keyId, ct);
        if (row is null)
        {
            return null;
        }

        var key = ToDomain(row);
        tracked.Keys[key] = row;
        return key;
    }

    public void Add(RoomKey key) => tracked.Keys[key] = null;

    public async Task<IReadOnlyList<RoomKey>> ListByReservation(TenantId tenantId, Guid reservationId, CancellationToken ct)
    {
        var result = tracked.Keys.Keys.Where(k => k.TenantId == tenantId && k.ReservationId == reservationId).ToList();
        var known = result.Select(k => k.Id).ToList();
        foreach (var row in await db.RoomKeys.Where(k => k.TenantId == tenantId.Value && k.ReservationId == reservationId && !known.Contains(k.Id)).ToListAsync(ct))
        {
            var key = ToDomain(row);
            tracked.Keys[key] = row;
            result.Add(key);
        }

        return result;
    }

    private static RoomKey ToDomain(RoomKeyRow r) => RoomKey.Restore(
        r.Id, new TenantId(r.TenantId), r.ReservationId, r.RoomId, r.ValidFrom, r.ValidTo, r.VendorRef, Enum.Parse<RoomKeyStatus>(r.Status), new UserId(r.IssuedBy), r.IssuedAt, r.CancelledAt);
}

internal sealed class GroupBlockRepository(HotelDbContext db, TrackedHotel tracked) : IGroupBlockRepository
{
    public async Task<GroupBlock?> Get(TenantId tenantId, Guid blockId, CancellationToken ct)
    {
        if (tracked.Blocks.Keys.SingleOrDefault(b => b.TenantId == tenantId && b.Id == blockId) is { } known)
        {
            return known;
        }

        var row = await db.GroupBlocks.Include(b => b.Lines).SingleOrDefaultAsync(b => b.TenantId == tenantId.Value && b.Id == blockId, ct);
        if (row is null)
        {
            return null;
        }

        var block = ToDomain(row);
        tracked.Blocks[block] = row;
        return block;
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => db.GroupBlocks.AnyAsync(b => b.TenantId == tenantId.Value && b.Code == code, ct);

    public void Add(GroupBlock block) => tracked.Blocks[block] = null;

    public async Task<IReadOnlyList<GroupBlock>> List(TenantId tenantId, CancellationToken ct) =>
        (await db.GroupBlocks.AsNoTracking().Include(b => b.Lines).Where(b => b.TenantId == tenantId.Value).OrderByDescending(b => b.Arrival).ThenBy(b => b.Code).ToListAsync(ct)).Select(ToDomain).ToList();

    public Task<int> PickedUp(TenantId tenantId, Guid blockId, Guid roomTypeId, CancellationToken ct) =>
        MemberQuery(tenantId, blockId).CountAsync(r => r.RoomTypeId == roomTypeId, ct);

    public Task<int> ActiveMembers(TenantId tenantId, Guid blockId, CancellationToken ct) => MemberQuery(tenantId, blockId).CountAsync(ct);

    public async Task<int> UnpickedRooms(TenantId tenantId, Guid roomTypeId, DateOnly from, DateOnly to, DateOnly today, Guid? excludeBlockId, CancellationToken ct)
    {
        var active = nameof(GroupBlockStatus.Active);
        var lines = await db.GroupBlocks.AsNoTracking()
            .Where(b => b.TenantId == tenantId.Value && b.Status == active && b.CutOffDate >= today && b.Arrival < to && b.Departure > from && (excludeBlockId == null || b.Id != excludeBlockId))
            .SelectMany(b => b.Lines.Where(l => l.RoomTypeId == roomTypeId).Select(l => new { BlockId = b.Id, l.Rooms }))
            .ToListAsync(ct);
        if (lines.Count == 0)
        {
            return 0;
        }

        var ids = lines.Select(l => l.BlockId).ToList();
        var block = nameof(LinkKind.Block);
        var statuses = FrontOfficeRepository.Active;
        var picked = await db.ReservationLinks.AsNoTracking()
            .Where(l => l.TenantId == tenantId.Value && l.Kind == block && ids.Contains(l.RelatedId))
            .Join(db.Reservations.AsNoTracking().Where(r => r.RoomTypeId == roomTypeId && statuses.Contains(r.Status)), l => new { l.TenantId, Id = l.ReservationId }, r => new { r.TenantId, r.Id }, (l, _) => l.RelatedId)
            .GroupBy(id => id)
            .Select(g => new { BlockId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        return lines.Sum(l => Math.Max(0, l.Rooms - (picked.Find(p => p.BlockId == l.BlockId)?.Count ?? 0)));
    }

    private IQueryable<ReservationRow> MemberQuery(TenantId tenantId, Guid blockId)
    {
        var block = nameof(LinkKind.Block);
        var statuses = FrontOfficeRepository.Active;
        return db.ReservationLinks.AsNoTracking()
            .Where(l => l.TenantId == tenantId.Value && l.Kind == block && l.RelatedId == blockId)
            .Join(db.Reservations.AsNoTracking().Where(r => statuses.Contains(r.Status)), l => new { l.TenantId, Id = l.ReservationId }, r => new { r.TenantId, r.Id }, (_, r) => r);
    }

    private static GroupBlock ToDomain(GroupBlockRow r) => GroupBlock.Restore(
        r.Id, new TenantId(r.TenantId), r.Code, r.Name, r.Arrival, r.Departure, r.CutOffDate, r.Currency, Enum.Parse<GroupBlockStatus>(r.Status),
        r.Lines.OrderBy(l => l.RoomTypeId).Select(l => new BlockLine(l.RoomTypeId, l.Rooms, l.NightlyRate)));
}

internal sealed class StayPackageRepository(HotelDbContext db, TrackedHotel tracked) : IStayPackageRepository
{
    public async Task<StayPackage?> Get(TenantId tenantId, Guid packageId, CancellationToken ct)
    {
        if (tracked.Packages.Keys.SingleOrDefault(p => p.TenantId == tenantId && p.Id == packageId) is { } known)
        {
            return known;
        }

        var row = await db.StayPackages.Include(p => p.Components).SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == packageId, ct);
        if (row is null)
        {
            return null;
        }

        var package = ToDomain(row);
        tracked.Packages[package] = row;
        return package;
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => db.StayPackages.AnyAsync(p => p.TenantId == tenantId.Value && p.Code == code, ct);

    public void Add(StayPackage package) => tracked.Packages[package] = null;

    public async Task<IReadOnlyList<StayPackage>> List(TenantId tenantId, CancellationToken ct) =>
        (await db.StayPackages.AsNoTracking().Include(p => p.Components).Where(p => p.TenantId == tenantId.Value).OrderBy(p => p.Code).ToListAsync(ct)).Select(ToDomain).ToList();

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PackageComponent>>> ComponentsFor(TenantId tenantId, IReadOnlyCollection<Guid> reservationIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, IReadOnlyList<PackageComponent>>();
        if (reservationIds.Count == 0)
        {
            return result;
        }

        var kind = nameof(LinkKind.Package);
        var ids = reservationIds.ToList();
        var links = await db.ReservationLinks.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.Kind == kind && ids.Contains(l.ReservationId)).Select(l => new { l.ReservationId, l.RelatedId }).ToListAsync(ct);
        if (links.Count == 0)
        {
            return result;
        }

        var packageIds = links.Select(l => l.RelatedId).Distinct().ToList();
        var components = await db.StayPackages.AsNoTracking().Where(p => p.TenantId == tenantId.Value && packageIds.Contains(p.Id)).Include(p => p.Components).ToListAsync(ct);
        foreach (var link in links)
        {
            var package = components.Find(p => p.Id == link.RelatedId);
            if (package is not null)
            {
                result[link.ReservationId] = package.Components.OrderBy(c => c.Position).Select(ToComponent).ToList();
            }
        }

        return result;
    }

    private static PackageComponent ToComponent(PackageComponentRow c) => new(Enum.Parse<FolioEntryKind>(c.Kind), c.Description, c.AmountPerNight, c.TaxRatePercent);

    private static StayPackage ToDomain(StayPackageRow r) => StayPackage.Restore(
        r.Id, new TenantId(r.TenantId), r.Code, r.Name, r.RoomTypeId, r.Currency, r.RoomAmount, r.Active, r.Components.OrderBy(c => c.Position).Select(ToComponent));
}

internal sealed class HousekeepingTaskRepository(HotelDbContext db, TrackedHotel tracked) : IHousekeepingTaskRepository
{
    public async Task<HousekeepingTask?> Get(TenantId tenantId, Guid taskId, CancellationToken ct)
    {
        if (tracked.Tasks.Keys.SingleOrDefault(t => t.TenantId == tenantId && t.Id == taskId) is { } known)
        {
            return known;
        }

        var row = await db.HousekeepingTasks.SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Id == taskId, ct);
        if (row is null)
        {
            return null;
        }

        var task = ToDomain(row);
        tracked.Tasks[task] = row;
        return task;
    }

    public void Add(HousekeepingTask task) => tracked.Tasks[task] = null;

    public async Task<IReadOnlyList<HousekeepingTask>> List(
        TenantId tenantId, HousekeepingTaskStatus? status, Guid? assignedTo, Guid? roomId, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.HousekeepingTasks.AsNoTracking().Where(t => t.TenantId == tenantId.Value);
        if (status is { } s)
        {
            var name = s.ToString();
            query = query.Where(t => t.Status == name);
        }

        if (assignedTo is { } user)
        {
            query = query.Where(t => t.AssignedTo == user);
        }

        if (roomId is { } room)
        {
            query = query.Where(t => t.RoomId == room);
        }

        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(t => t.CreatedAt < at || (t.CreatedAt == at && t.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).Take(take + 1).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, int>> OpenCountsByRoom(TenantId tenantId, CancellationToken ct)
    {
        string[] open = [nameof(HousekeepingTaskStatus.Assigned), nameof(HousekeepingTaskStatus.InProgress)];
        return await db.HousekeepingTasks.AsNoTracking().Where(t => t.TenantId == tenantId.Value && open.Contains(t.Status))
            .GroupBy(t => t.RoomId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
    }

    private static HousekeepingTask ToDomain(HousekeepingTaskRow r) => HousekeepingTask.Restore(
        r.Id, new TenantId(r.TenantId), r.RoomId, new UserId(r.AssignedTo), Enum.Parse<HousekeepingTaskKind>(r.Kind), r.Note, Enum.Parse<HousekeepingTaskStatus>(r.Status), new UserId(r.CreatedBy),
        r.CreatedAt, r.CompletedAt);
}

internal sealed class StayBoardQuery(HotelDbContext db) : IStayBoardQuery
{
    public async Task<IReadOnlyList<InHouseRoom>> InHouse(TenantId tenantId, CancellationToken ct)
    {
        var checkedIn = nameof(ReservationStatus.CheckedIn);
        var rows = await db.Reservations.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.Status == checkedIn && r.RoomId != null)
            .Select(r => new { RoomId = r.RoomId!.Value, r.Id, r.Arrival, r.Departure }).ToListAsync(ct);
        return rows.Select(r => new InHouseRoom(r.RoomId, r.Id, r.Arrival, r.Departure)).ToList();
    }
}

internal sealed partial class HotelUnitOfWork
{
    private void SyncFrontOffice()
    {
        foreach (var (tenant, g) in tracked.NewGuarantees.ToList())
        {
            db.Guarantees.Add(new GuaranteeRow
            {
                TenantId = tenant.Value, ReservationId = g.ReservationId, Kind = g.Kind.ToString(), DepositAmount = g.DepositAmount, ActorId = g.Audit.Actor.Value, Terminal = g.Audit.Terminal,
                ReasonCode = g.Audit.Reason.Value, CorrelationId = g.Audit.CorrelationId, At = g.At,
            });
            PublishChanges(tenant, "Reservation", g.ReservationId, [HotelChange.Of("GuaranteeSet", $"{g.Kind} {g.DepositAmount}", g.Audit, g.At)]);
        }

        tracked.NewGuarantees.Clear();

        foreach (var (tenant, l) in tracked.NewLinks.ToList())
        {
            db.ReservationLinks.Add(new ReservationLinkRow
            {
                TenantId = tenant.Value, ReservationId = l.ReservationId, Kind = l.Kind.ToString(), RelatedId = l.RelatedId, ActorId = l.Audit.Actor.Value, Terminal = l.Audit.Terminal,
                ReasonCode = l.Audit.Reason.Value, CorrelationId = l.Audit.CorrelationId, At = l.At,
            });
            PublishChanges(tenant, "Reservation", l.ReservationId, [HotelChange.Of("Linked", $"{l.Kind} {l.RelatedId}", l.Audit, l.At)]);
        }

        tracked.NewLinks.Clear();

        foreach (var (key, existing) in tracked.Keys.ToList())
        {
            var row = existing ?? db.RoomKeys.Add(new RoomKeyRow
            {
                TenantId = key.TenantId.Value, Id = key.Id, ReservationId = key.ReservationId, RoomId = key.RoomId, ValidFrom = key.ValidFrom, ValidTo = key.ValidTo, VendorRef = key.VendorRef,
                IssuedBy = key.IssuedBy.Value, IssuedAt = key.IssuedAt,
            }).Entity;
            tracked.Keys[key] = row;
            row.Status = key.Status.ToString();
            row.CancelledAt = key.CancelledAt;
            if (key.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(key.TenantId, "RoomKey", key.Id, key.PendingChanges);
            key.ClearPendingChanges();
        }

        foreach (var (block, existing) in tracked.Blocks.ToList())
        {
            var first = block.PendingChanges.Count > 0 ? block.PendingChanges[0] : null;
            var row = existing ?? db.GroupBlocks.Add(new GroupBlockRow
            {
                TenantId = block.TenantId.Value, Id = block.Id, Code = block.Code, Name = block.Name, Arrival = block.Arrival, Departure = block.Departure, CutOffDate = block.CutOffDate,
                Currency = block.Currency, CreatedBy = first?.Audit.Actor.Value ?? Guid.Empty, CreatedAt = first?.At ?? DateTimeOffset.UnixEpoch,
                Lines = block.Lines.Select(l => new GroupBlockLineRow { TenantId = block.TenantId.Value, BlockId = block.Id, RoomTypeId = l.RoomTypeId, Rooms = l.Rooms, NightlyRate = l.NightlyRate }).ToList(),
            }).Entity;
            tracked.Blocks[block] = row;
            row.Status = block.Status.ToString();
            if (block.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(block.TenantId, "GroupBlock", block.Id, block.PendingChanges);
            block.ClearPendingChanges();
        }

        foreach (var (package, existing) in tracked.Packages.ToList())
        {
            var first = package.PendingChanges.Count > 0 ? package.PendingChanges[0] : null;
            var row = existing ?? db.StayPackages.Add(new StayPackageRow
            {
                TenantId = package.TenantId.Value, Id = package.Id, Code = package.Code, Name = package.Name, RoomTypeId = package.RoomTypeId, Currency = package.Currency,
                RoomAmount = package.RoomAmountPerNight, CreatedBy = first?.Audit.Actor.Value ?? Guid.Empty, CreatedAt = first?.At ?? DateTimeOffset.UnixEpoch,
                Components = package.Components.Select((c, i) => new PackageComponentRow
                {
                    TenantId = package.TenantId.Value, PackageId = package.Id, Position = i, Kind = c.Kind.ToString(), Description = c.Description, AmountPerNight = c.AmountPerNight,
                    TaxRatePercent = c.TaxRatePercent,
                }).ToList(),
            }).Entity;
            tracked.Packages[package] = row;
            row.Active = package.Active;
            if (package.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(package.TenantId, "StayPackage", package.Id, package.PendingChanges);
            package.ClearPendingChanges();
        }

        foreach (var (task, existing) in tracked.Tasks.ToList())
        {
            var row = existing ?? db.HousekeepingTasks.Add(new HousekeepingTaskRow
            {
                TenantId = task.TenantId.Value, Id = task.Id, RoomId = task.RoomId, AssignedTo = task.AssignedTo.Value, Kind = task.Kind.ToString(), Note = task.Note, CreatedBy = task.CreatedBy.Value,
                CreatedAt = task.CreatedAt,
            }).Entity;
            tracked.Tasks[task] = row;
            row.Status = task.Status.ToString();
            row.CompletedAt = task.CompletedAt;
            if (task.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(task.TenantId, "HousekeepingTask", task.Id, task.PendingChanges);
            task.ClearPendingChanges();
        }
    }
}
