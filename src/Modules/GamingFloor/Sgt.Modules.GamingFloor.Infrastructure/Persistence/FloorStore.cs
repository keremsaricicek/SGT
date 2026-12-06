using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.GamingFloor.Domain;
using Sgt.Modules.GamingFloor.Domain.Slots;

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence;

internal sealed class TrackedFloor
{
    public Dictionary<GamingTable, TableRow?> Tables { get; } = [];

    public Dictionary<Rating, RatingRow?> Ratings { get; } = [];

    public Dictionary<CasinoTerminal, TerminalRow?> Terminals { get; } = [];

    public Dictionary<SlotMachine, SlotMachineRow?> Machines { get; } = [];

    public List<RecordedReading> Readings { get; } = [];

    public List<(TenantId TenantId, FloorChange Change)> ExtraChanges { get; } = [];
}

internal static class FloorMapping
{
    public static GamingTable ToDomain(TableRow r) => GamingTable.Restore(
        r.Id, new TenantId(r.TenantId), r.Code, Enum.Parse<GameType>(r.GameType), r.Currency, r.MinBet, r.MaxBet, r.HouseEdgePercent, r.HandsPerHour,
        r.Sessions.OrderBy(s => s.OpenedAt).Select(s => new TableSession(s.Id, s.OpenedAt, new UserId(s.OpenedBy), s.ClosedAt, s.ClosedBy is { } c ? new UserId(c) : null, s.OpeningStock, s.ClosingStock)), r.IsActive);

    public static Rating ToDomain(RatingRow r) => Rating.Restore(
        r.Id, new TenantId(r.TenantId), r.PlayerId, r.TableId, r.TableCode, r.Currency, r.HouseEdgePercent, r.HandsPerHour, r.StartedAt,
        new UserId(r.StartedBy), r.FinishedAt, r.AverageBet, r.PlayerResult, r.TheoreticalWin,
        r.Corrections.OrderBy(c => c.At).Select(c => new RatingCorrection(
            c.Id, c.PreviousAverageBet, c.PreviousPlayerResult, c.AverageBet, c.PlayerResult,
            new AuditContext(new UserId(c.ActorId), c.Terminal, ReasonCode.Of(c.ReasonCode), c.CorrelationId), c.At)),
        r.Seat, r.OpeningChips, r.ChipsInFront, r.TotalBet, r.HandCount, r.HandResult, r.LastEntryAt);

    public static CasinoTerminal ToDomain(TerminalRow r) =>
        CasinoTerminal.Restore(r.Id, new TenantId(r.TenantId), r.Code, Enum.Parse<TerminalKind>(r.Kind), r.RegisteredAt, r.RevokedAt, r.KeyHash);

    public static void CopyTo(CasinoTerminal t, TerminalRow r)
    {
        r.Id = t.Id;
        r.TenantId = t.TenantId.Value;
        r.Code = t.Code;
        r.Kind = t.Kind.ToString();
        r.RegisteredAt = t.RegisteredAt;
        r.RevokedAt = t.RevokedAt;
        r.KeyHash = t.KeyHash;
    }

    public static ChipEntryRow ToRow(TenantId tenantId, string currency, ChipEntry e) => new()
    {
        TenantId = tenantId.Value, RequestId = e.RequestId, Id = e.Id, RatingId = e.RatingId, Kind = e.Kind.ToString(), Bet = e.Bet,
        ChipDelta = e.ChipDelta, ChipsAfter = e.ChipsAfter, TotalBetAfter = e.TotalBetAfter, HandNumber = e.HandNumber,
        ActorId = e.Audit.Actor.Value, Terminal = e.Audit.Terminal, ReasonCode = e.Audit.Reason.Value, CorrelationId = e.Audit.CorrelationId, At = e.At, Currency = currency,
    };

    public static ChipEntry ToDomain(ChipEntryRow r) => new(
        r.Id, r.RatingId, r.RequestId, Enum.Parse<ChipEntryKind>(r.Kind), r.Bet, r.ChipDelta, r.ChipsAfter, r.TotalBetAfter, r.HandNumber,
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.At);

    /// <summary>Chip girişi PlayerChipsChangedV1 olarak kayıttan kurulur (zaman eşleşmesi tahmini yok).</summary>
    public static PlayerChipsChangedV1 ToEvent(Rating x, ChipEntry e) => new(
        e.Id, e.Audit.CorrelationId, e.At, x.TenantId, e.Audit, e.RequestId, x.Id, x.PlayerId, x.TableId, x.TableCode, x.Currency, x.Seat,
        e.Kind.ToString(), e.Bet, e.ChipDelta, e.ChipsAfter, e.TotalBetAfter, e.HandNumber);

    public static void CopyTo(GamingTable t, TableRow r)
    {
        r.Id = t.Id;
        r.TenantId = t.TenantId.Value;
        r.Code = t.Code;
        r.GameType = t.GameType.ToString();
        r.Currency = t.Currency;
        r.MinBet = t.MinBet;
        r.MaxBet = t.MaxBet;
        r.HouseEdgePercent = t.HouseEdgePercent;
        r.HandsPerHour = t.HandsPerHour;
        r.IsActive = t.IsActive;
        foreach (var s in t.Sessions)
        {
            var row = r.Sessions.SingleOrDefault(x => x.Id == s.Id);
            if (row is null)
            {
                r.Sessions.Add(new TableSessionRow
                {
                    Id = s.Id, TableId = t.Id, OpenedAt = s.OpenedAt, OpenedBy = s.OpenedBy.Value, ClosedAt = s.ClosedAt, ClosedBy = s.ClosedBy?.Value,
                    OpeningStock = s.OpeningStock, ClosingStock = s.ClosingStock,
                });
            }
            else
            {
                row.ClosedAt = s.ClosedAt;
                row.ClosedBy = s.ClosedBy?.Value;
                row.ClosingStock = s.ClosingStock;
            }
        }
    }

    public static void CopyTo(Rating x, RatingRow r)
    {
        r.Id = x.Id;
        r.TenantId = x.TenantId.Value;
        r.PlayerId = x.PlayerId;
        r.TableId = x.TableId;
        r.TableCode = x.TableCode;
        r.Currency = x.Currency;
        r.HouseEdgePercent = x.HouseEdgePercent;
        r.HandsPerHour = x.HandsPerHour;
        r.StartedAt = x.StartedAt;
        r.StartedBy = x.StartedBy.Value;
        r.FinishedAt = x.FinishedAt;
        r.AverageBet = x.AverageBet;
        r.PlayerResult = x.PlayerResult;
        r.TheoreticalWin = x.TheoreticalWin;
        r.Seat = x.Seat;
        r.OpeningChips = x.OpeningChips;
        r.ChipsInFront = x.ChipsInFront;
        r.TotalBet = x.TotalBet;
        r.HandCount = x.HandCount;
        r.HandResult = x.HandResult;
        r.LastEntryAt = x.LastEntryAt;
        var persisted = r.Corrections.Select(c => c.Id).ToHashSet();
        r.Corrections.AddRange(x.Corrections.Where(c => !persisted.Contains(c.Id)).Select(c => new RatingCorrectionRow
        {
            Id = c.Id, RatingId = x.Id, PreviousAverageBet = c.PreviousAverageBet, PreviousPlayerResult = c.PreviousPlayerResult,
            AverageBet = c.AverageBet, PlayerResult = c.PlayerResult, ActorId = c.Audit.Actor.Value, Terminal = c.Audit.Terminal,
            ReasonCode = c.Audit.Reason.Value, CorrelationId = c.Audit.CorrelationId, At = c.At,
        }));
    }

    /// <summary>Rating bitişi/düzeltmesi PlayerRatedV1 (loyalty), diğerleri FloorChangedV1 olarak yayınlanır.</summary>
    public static IIntegrationEvent ToEvent(TenantId tenantId, FloorChange change, Rating? rating) =>
        rating is not null && change.Kind is FloorChangeKind.RatingFinished or FloorChangeKind.RatingCorrected
            ? new PlayerRatedV1(
                change.Id, change.Audit.CorrelationId, change.OccurredAt, tenantId, change.Audit, rating.Id, rating.PlayerId, rating.TableCode,
                rating.Currency, rating.AverageBet!.Value, rating.PlayerResult, rating.TheoreticalWin!.Value, rating.StartedAt, rating.FinishedAt!.Value,
                change.Kind == FloorChangeKind.RatingCorrected)
            : new FloorChangedV1(change.Id, change.Audit.CorrelationId, change.OccurredAt, tenantId, change.Audit, change.Kind.ToString(), change.Detail);
}

internal sealed class TableRepository(FloorDbContext db, TrackedFloor tracked) : ITableRepository
{
    public async Task<GamingTable?> Get(TenantId tenantId, Guid tableId, CancellationToken ct)
    {
        var row = await db.Tables.Include(t => t.Sessions).SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Id == tableId, ct);
        if (row is null)
        {
            return null;
        }

        var table = FloorMapping.ToDomain(row);
        tracked.Tables[table] = row;
        return table;
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) =>
        db.Tables.AnyAsync(t => t.TenantId == tenantId.Value && t.Code == code, ct);

    public async Task<IReadOnlyList<GamingTable>> List(TenantId tenantId, CancellationToken ct) =>
        (await db.Tables.AsNoTracking().Include(t => t.Sessions.Where(s => s.ClosedAt == null)).Where(t => t.TenantId == tenantId.Value).ToListAsync(ct))
        .Select(FloorMapping.ToDomain).ToList();

    public void Add(GamingTable table) => tracked.Tables[table] = null;

    public async Task<IReadOnlyList<ClosedTableSession>> ClosedSessions(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken ct)
    {
        var rows = await db.Tables.AsNoTracking()
            .Where(t => t.TenantId == tenantId.Value)
            .SelectMany(t => t.Sessions.Where(s => s.ClosedAt != null && s.ClosedAt >= from && s.ClosedAt < to).Select(s => new { t.Code, t.Currency, Session = s }))
            .OrderBy(x => x.Session.ClosedAt).ThenBy(x => x.Session.Id).Take(take).ToListAsync(ct);
        return rows.Select(x => new ClosedTableSession(
            x.Code, x.Currency,
            new TableSession(x.Session.Id, x.Session.OpenedAt, new UserId(x.Session.OpenedBy), x.Session.ClosedAt, x.Session.ClosedBy is { } c ? new UserId(c) : null, x.Session.OpeningStock, x.Session.ClosingStock))).ToList();
    }
}

internal sealed class TableDirectoryQuery(FloorDbContext db) : Sgt.Modules.GamingFloor.Contracts.ITableDirectoryQuery
{
    public Task<Sgt.Modules.GamingFloor.Contracts.TableInfoDto?> Find(TenantId tenantId, string tableCode, CancellationToken ct)
    {
        var code = (tableCode ?? string.Empty).Trim().ToUpperInvariant();
        return db.Tables.AsNoTracking().Where(t => t.TenantId == tenantId.Value && t.Code == code)
            .Select(t => new Sgt.Modules.GamingFloor.Contracts.TableInfoDto(t.Code, t.Currency, t.IsActive, t.Sessions.Any(s => s.ClosedAt == null)))
            .SingleOrDefaultAsync(ct);
    }
}

internal sealed class RatingRepository(FloorDbContext db, TrackedFloor tracked) : IRatingRepository
{
    public Task<Rating?> Get(TenantId tenantId, Guid ratingId, CancellationToken ct) =>
        Load(r => r.TenantId == tenantId.Value && r.Id == ratingId, ct);

    public Task<Rating?> RunningForPlayer(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        Load(r => r.TenantId == tenantId.Value && r.PlayerId == playerId && r.FinishedAt == null, ct);

    public Task<int> RunningAtTable(TenantId tenantId, Guid tableId, CancellationToken ct) =>
        db.Ratings.CountAsync(r => r.TenantId == tenantId.Value && r.TableId == tableId && r.FinishedAt == null, ct);

    public async Task<IReadOnlyList<Rating>> Running(TenantId tenantId, Guid? tableId, CancellationToken ct) =>
        (await db.Ratings.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.FinishedAt == null && (tableId == null || r.TableId == tableId))
            .OrderBy(r => r.StartedAt).ToListAsync(ct))
        .Select(FloorMapping.ToDomain).ToList();

    public async Task<ChipEntry?> FindEntry(TenantId tenantId, Guid requestId, CancellationToken ct)
    {
        var row = await db.ChipEntries.AsNoTracking().SingleOrDefaultAsync(c => c.TenantId == tenantId.Value && c.RequestId == requestId, ct);
        return row is null ? null : FloorMapping.ToDomain(row);
    }

    public Task<bool> SeatTaken(TenantId tenantId, Guid tableId, int seat, CancellationToken ct) =>
        db.Ratings.AnyAsync(r => r.TenantId == tenantId.Value && r.TableId == tableId && r.Seat == seat && r.FinishedAt == null, ct);

    public async Task<decimal> HandResultSince(TenantId tenantId, Guid tableId, DateTimeOffset since, CancellationToken ct) =>
        await db.Ratings.Where(r => r.TenantId == tenantId.Value && r.TableId == tableId && r.StartedAt >= since).SumAsync(r => r.HandResult, ct);

    public void Add(Rating rating) => tracked.Ratings[rating] = null;

    private async Task<Rating?> Load(System.Linq.Expressions.Expression<Func<RatingRow, bool>> filter, CancellationToken ct)
    {
        var row = await db.Ratings.Include(r => r.Corrections).SingleOrDefaultAsync(filter, ct);
        if (row is null)
        {
            return null;
        }

        var rating = FloorMapping.ToDomain(row);
        tracked.Ratings[rating] = row;
        return rating;
    }
}

internal sealed class TerminalRepository(FloorDbContext db, TrackedFloor tracked) : ITerminalRepository
{
    public Task<CasinoTerminal?> Get(TenantId tenantId, Guid terminalId, CancellationToken ct) =>
        Load(t => t.TenantId == tenantId.Value && t.Id == terminalId, ct);

    public Task<CasinoTerminal?> GetByCode(TenantId tenantId, string normalizedCode, CancellationToken ct) =>
        Load(t => t.TenantId == tenantId.Value && t.Code == normalizedCode, ct);

    public async Task<CasinoTerminal?> FindActive(TenantId tenantId, string terminal, CancellationToken ct)
    {
        var code = CasinoTerminal.Normalize(terminal);
        var row = await db.Terminals.AsNoTracking().SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Code == code && t.RevokedAt == null, ct);
        return row is null ? null : FloorMapping.ToDomain(row);
    }

    public async Task<IReadOnlyList<CasinoTerminal>> List(TenantId tenantId, CancellationToken ct) =>
        (await db.Terminals.AsNoTracking().Where(t => t.TenantId == tenantId.Value).ToListAsync(ct)).Select(FloorMapping.ToDomain).ToList();

    public void Add(CasinoTerminal terminal) => tracked.Terminals[terminal] = null;

    private async Task<CasinoTerminal?> Load(System.Linq.Expressions.Expression<Func<TerminalRow, bool>> filter, CancellationToken ct)
    {
        var row = await db.Terminals.SingleOrDefaultAsync(filter, ct);
        if (row is null)
        {
            return null;
        }

        var terminal = FloorMapping.ToDomain(row);
        tracked.Terminals[terminal] = row;
        return terminal;
    }
}

internal sealed class FloorUnitOfWork(FloorDbContext db, TrackedFloor tracked, IntegrationEventSerializer serializer) : IFloorUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        foreach (var (table, existing) in tracked.Tables.ToList())
        {
            var row = existing ?? db.Tables.Add(new TableRow()).Entity;
            tracked.Tables[table] = row;
            FloorMapping.CopyTo(table, row);
            Publish(table.TenantId, table.PendingChanges, null);
        }

        foreach (var (rating, existing) in tracked.Ratings.ToList())
        {
            var row = existing ?? db.Ratings.Add(new RatingRow()).Entity;
            tracked.Ratings[rating] = row;
            FloorMapping.CopyTo(rating, row);
            Publish(rating.TenantId, rating.PendingChanges, rating);
            foreach (var entry in rating.PendingEntries)
            {
                db.ChipEntries.Add(FloorMapping.ToRow(rating.TenantId, rating.Currency, entry));
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(FloorMapping.ToEvent(rating, entry)));
            }
        }

        foreach (var (terminal, existing) in tracked.Terminals.ToList())
        {
            var row = existing ?? db.Terminals.Add(new TerminalRow()).Entity;
            tracked.Terminals[terminal] = row;
            FloorMapping.CopyTo(terminal, row);
            Publish(terminal.TenantId, terminal.PendingChanges, null);
        }

        foreach (var (machine, existing) in tracked.Machines.ToList())
        {
            var row = existing ?? db.SlotMachines.Add(new SlotMachineRow()).Entity;
            tracked.Machines[machine] = row;
            SlotMapping.CopyTo(machine, row);
            Publish(machine.TenantId, machine.PendingChanges, null);
            machine.ClearPendingChanges();
        }

        foreach (var reading in tracked.Readings)
        {
            var tenant = tracked.Machines.Keys.Single(m => m.Id == reading.MachineId).TenantId;
            db.MeterReadings.Add(SlotMapping.ToRow(tenant, reading));
        }

        tracked.Readings.Clear();
        foreach (var (tenantId, change) in tracked.ExtraChanges)
        {
            Publish(tenantId, [change], null);
        }

        tracked.ExtraChanges.Clear();

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Masa, rating veya makine aynı anda başka bir işlemle değiştirildi.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı masa kodu, açık masa, süren rating veya okuma aynı anda kaydedildi.", e);
        }

        foreach (var table in tracked.Tables.Keys)
        {
            table.ClearPendingChanges();
        }

        foreach (var rating in tracked.Ratings.Keys)
        {
            rating.ClearPendingChanges();
        }

        foreach (var terminal in tracked.Terminals.Keys)
        {
            terminal.ClearPendingChanges();
        }
    }

    private void Publish(TenantId tenantId, IEnumerable<FloorChange> changes, Rating? rating)
    {
        foreach (var change in changes)
        {
            db.Set<OutboxMessage>().Add(serializer.ToOutbox(FloorMapping.ToEvent(tenantId, change, rating)));
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<FloorDbContext>
{
    public FloorDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FloorDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", FloorDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
