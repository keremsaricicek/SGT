using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

internal static class RemovableMapping
{
    public static void CopyNew(RemovableRow row, ReversibleRecord r)
    {
        row.TenantId = r.TenantId.Value;
        row.Id = r.Id;
        row.AddedAt = r.AddedAt;
        AuditMapping.Copy(r.AddedAudit, row);
        CopyRemoval(r, row);
    }

    public static void CopyRemoval(ReversibleRecord r, RemovableRow row)
    {
        row.RemovedBy = r.RemovedAudit?.Actor.Value;
        row.RemovedAt = r.RemovedAt;
        row.RemovedTerminal = r.RemovedAudit?.Terminal;
        row.RemovedReasonCode = r.RemovedAudit?.Reason.Value;
        row.RemovedCorrelationId = r.RemovedAudit?.CorrelationId;
    }

    public static AuditContext? RemovedAudit(RemovableRow r) =>
        r.RemovedBy is { } by && r.RemovedTerminal is not null && r.RemovedReasonCode is not null && r.RemovedCorrelationId is { } c
            ? new AuditContext(new UserId(by), r.RemovedTerminal, ReasonCode.Of(r.RemovedReasonCode), c)
            : null;

    public static IQueryable<T> Page<T>(IQueryable<T> source, TenantId tenantId, RecordPageRequest page)
        where T : RemovableRow
    {
        var query = source.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Active is { } active)
        {
            query = active ? query.Where(r => r.RemovedAt == null) : query.Where(r => r.RemovedAt != null);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.AddedAt < at || (r.AddedAt == at && r.Id.CompareTo(id) < 0));
        }

        return query.OrderByDescending(r => r.AddedAt).ThenByDescending(r => r.Id).Take(page.Take);
    }
}

internal sealed class GamingBanRepository(HrDbContext db) : IGamingBanRepository
{
    private readonly Dictionary<Guid, GamingBanRow> _tracked = [];

    public async Task<GamingBan?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.GamingBans.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public Task<bool> ActiveExists(TenantId tenantId, EmployeeId employeeId, CancellationToken ct) =>
        db.GamingBans.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && r.RemovedAt == null, ct);

    public async Task<GamingBan?> ActiveFor(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
    {
        var row = await db.GamingBans.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && r.RemovedAt == null, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(GamingBan ban)
    {
        var row = new GamingBanRow { EmployeeId = ban.EmployeeId.Value, Reason = ban.Reason };
        RemovableMapping.CopyNew(row, ban);
        db.GamingBans.Add(row);
    }

    public void SaveRemoval(GamingBan ban) => RemovableMapping.CopyRemoval(ban, _tracked[ban.Id]);

    public async Task<IReadOnlyList<GamingBan>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var source = db.GamingBans.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.EmployeeId is { } employee)
        {
            source = source.Where(r => r.EmployeeId == employee.Value);
        }

        return (await RemovableMapping.Page(source, tenantId, page).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static GamingBan ToDomain(GamingBanRow r) =>
        GamingBan.Restore(r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.Reason, AuditMapping.ToAudit(r), r.AddedAt, RemovableMapping.RemovedAudit(r), r.RemovedAt);
}

internal sealed class BlacklistRepository(HrDbContext db, IPersonalDataProtector protector) : IBlacklistRepository
{
    private readonly Dictionary<Guid, BlacklistRow> _tracked = [];

    public async Task<StaffBlacklistEntry?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Blacklist.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public Task<bool> ActiveExists(TenantId tenantId, IdentityDocumentType type, string documentNumber, CancellationToken ct)
    {
        var typeName = type.ToString();
        var blind = protector.BlindIndex(IdentityNumber.Normalize(documentNumber));
        return db.Blacklist.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.DocumentType == typeName && r.DocumentBlindIndex == blind && r.RemovedAt == null, ct);
    }

    public void Add(StaffBlacklistEntry e)
    {
        var row = new BlacklistRow
        {
            DocumentType = e.DocumentType.ToString(), DocumentBlindIndex = protector.BlindIndex(e.DocumentNumber), DocumentEncrypted = protector.Protect(e.DocumentNumber),
            FirstName = e.FirstName, LastName = e.LastName, Reason = e.Reason,
        };
        RemovableMapping.CopyNew(row, e);
        db.Blacklist.Add(row);
    }

    public void SaveRemoval(StaffBlacklistEntry e) => RemovableMapping.CopyRemoval(e, _tracked[e.Id]);

    public async Task<IReadOnlyList<StaffBlacklistEntry>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (await RemovableMapping.Page(db.Blacklist, tenantId, page).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private StaffBlacklistEntry ToDomain(BlacklistRow r) =>
        StaffBlacklistEntry.Restore(
            r.Id, new TenantId(r.TenantId), Enum.Parse<IdentityDocumentType>(r.DocumentType), protector.Unprotect(r.DocumentEncrypted), r.FirstName, r.LastName, r.Reason,
            AuditMapping.ToAudit(r), r.AddedAt, RemovableMapping.RemovedAudit(r), r.RemovedAt);
}

/// <summary>Kara listedeki kimlik işe alınamaz (Spec 040 KK3).</summary>
internal sealed class BlacklistHiringGuard(IBlacklistRepository blacklist) : IHiringGuard
{
    public async Task<Result> CanHire(TenantId tenantId, IdentityDocumentType type, string documentNumber, CancellationToken ct) =>
        await blacklist.ActiveExists(tenantId, type, documentNumber, ct) ? HrErrors.Blacklisted : Result.Success();
}

internal sealed class BackgroundCheckRepository(HrDbContext db) : IBackgroundCheckRepository
{
    public async Task<BackgroundCheck?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.BackgroundChecks.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(BackgroundCheck c)
    {
        var row = new BackgroundCheckRow
        {
            TenantId = c.TenantId.Value, Id = c.Id, EmployeeId = c.EmployeeId?.Value, CandidateId = c.CandidateId, Kind = c.Kind.ToString(), Result = c.Result.ToString(),
            ValidUntil = c.ValidUntil, RecordedAt = c.RecordedAt,
        };
        AuditMapping.Copy(c.Audit, row);
        db.BackgroundChecks.Add(row);
    }

    public async Task<IReadOnlyList<BackgroundCheck>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.BackgroundChecks.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.EmployeeId is { } employee)
        {
            query = query.Where(r => r.EmployeeId == employee.Value);
        }

        if (page.CandidateId is { } candidate)
        {
            query = query.Where(r => r.CandidateId == candidate);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RecordedAt < at || (r.RecordedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static BackgroundCheck ToDomain(BackgroundCheckRow r) =>
        BackgroundCheck.Restore(
            r.Id, new TenantId(r.TenantId), r.EmployeeId is { } e ? new EmployeeId(e) : null, r.CandidateId, Enum.Parse<BackgroundCheckKind>(r.Kind), Enum.Parse<BackgroundCheckResult>(r.Result),
            r.ValidUntil, AuditMapping.ToAudit(r), r.RecordedAt);
}

internal sealed class PerformanceRepository(HrDbContext db) : IPerformanceRepository
{
    public async Task<PerformanceReview?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.PerformanceReviews.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(PerformanceReview p)
    {
        var row = new PerformanceRow
        {
            TenantId = p.TenantId.Value, Id = p.Id, EmployeeId = p.EmployeeId.Value, PeriodStart = p.PeriodStart, PeriodEnd = p.PeriodEnd, Score = p.Score, Comment = p.Comment, RecordedAt = p.RecordedAt,
        };
        AuditMapping.Copy(p.Audit, row);
        db.PerformanceReviews.Add(row);
    }

    public async Task<IReadOnlyList<PerformanceReview>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.PerformanceReviews.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.EmployeeId is { } employee)
        {
            query = query.Where(r => r.EmployeeId == employee.Value);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RecordedAt < at || (r.RecordedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static PerformanceReview ToDomain(PerformanceRow r) =>
        PerformanceReview.Restore(r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.PeriodStart, r.PeriodEnd, r.Score, r.Comment, AuditMapping.ToAudit(r), r.RecordedAt);
}

internal sealed class DisciplineRepository(HrDbContext db) : IDisciplineRepository
{
    public async Task<DisciplineRecord?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.DisciplineRecords.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(DisciplineRecord d)
    {
        var row = new DisciplineRow
        {
            TenantId = d.TenantId.Value, Id = d.Id, EmployeeId = d.EmployeeId.Value, Kind = d.Kind.ToString(), Date = d.Date, Description = d.Description, RecordedAt = d.RecordedAt,
        };
        AuditMapping.Copy(d.Audit, row);
        db.DisciplineRecords.Add(row);
    }

    public async Task<IReadOnlyList<DisciplineRecord>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.DisciplineRecords.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.EmployeeId is { } employee)
        {
            query = query.Where(r => r.EmployeeId == employee.Value);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RecordedAt < at || (r.RecordedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static DisciplineRecord ToDomain(DisciplineRow r) =>
        DisciplineRecord.Restore(r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), Enum.Parse<DisciplineKind>(r.Kind), r.Date, r.Description, AuditMapping.ToAudit(r), r.RecordedAt);
}

internal sealed class CandidateRepository(HrDbContext db, IPersonalDataProtector protector) : ICandidateRepository
{
    private readonly Dictionary<Guid, CandidateRow> _tracked = [];

    public async Task<Candidate?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Candidates.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(Candidate c)
    {
        var row = new CandidateRow
        {
            TenantId = c.TenantId.Value, Id = c.Id, FirstName = c.FirstName, LastName = c.LastName, ContactEncrypted = c.Contact is null ? null : protector.Protect(c.Contact),
            Position = c.Position, Stage = c.Stage.ToString(), Revision = c.Revision, HiredEmployeeId = c.HiredEmployeeId, CreatedAt = c.CreatedAt,
        };
        AuditMapping.Copy(c.CreatedAudit, row);
        db.Candidates.Add(row);
        AddChange(c.Application());
    }

    public void SaveStageChange(Candidate c, CandidateStageChange change)
    {
        var row = _tracked[c.Id];
        row.Stage = c.Stage.ToString();
        row.Revision = c.Revision;
        row.HiredEmployeeId = c.HiredEmployeeId;
        AddChange(change);
    }

    private void AddChange(CandidateStageChange change)
    {
        var tenant = _tracked.TryGetValue(change.CandidateId, out var tracked) ? tracked.TenantId : db.Candidates.Local.First(r => r.Id == change.CandidateId).TenantId;
        var row = new CandidateStageRow { TenantId = tenant, CandidateId = change.CandidateId, Seq = change.Seq, FromStage = change.From?.ToString(), ToStage = change.To.ToString(), At = change.At };
        AuditMapping.Copy(change.Audit, row);
        db.CandidateStages.Add(row);
    }

    public async Task<IReadOnlyList<CandidateStageChange>> History(TenantId tenantId, Guid candidateId, int take, CancellationToken ct) =>
        (await db.CandidateStages.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.CandidateId == candidateId).OrderBy(r => r.Seq).Take(take).ToListAsync(ct))
        .Select(r => new CandidateStageChange(
            r.CandidateId, r.Seq, r.FromStage is null ? null : Enum.Parse<CandidateStage>(r.FromStage), Enum.Parse<CandidateStage>(r.ToStage), AuditMapping.ToAudit(r), r.At)).ToList();

    public async Task<IReadOnlyList<Candidate>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Candidates.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Stage is { } stage)
        {
            var name = stage.ToString();
            query = query.Where(r => r.Stage == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.CreatedAt < at || (r.CreatedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private Candidate ToDomain(CandidateRow r) =>
        Candidate.Restore(
            r.Id, new TenantId(r.TenantId), r.FirstName, r.LastName, r.ContactEncrypted is null ? null : protector.Unprotect(r.ContactEncrypted), r.Position, Enum.Parse<CandidateStage>(r.Stage),
            r.Revision, r.HiredEmployeeId, AuditMapping.ToAudit(r), r.CreatedAt);
}

/// <summary>Personel oyun yasağı sorgusu: yasak, personelin bağlı oyuncu kaydı üzerinden oyuncuya uygulanır (Spec 040 KK2).</summary>
internal sealed class StaffGamingBanQuery(HrDbContext db) : IStaffGamingBanQuery
{
    public async Task<bool> IsBanned(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        (await BannedAmong(tenantId, [playerId], ct)).Contains(playerId);

    public async Task<IReadOnlySet<Guid>> BannedAmong(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        var ids = playerIds.Distinct().ToList();
        var banned = await (
            from e in db.Employees.AsNoTracking()
            join b in db.GamingBans.AsNoTracking() on new { e.TenantId, e.Id } equals new { b.TenantId, Id = b.EmployeeId }
            where e.TenantId == tenantId.Value && e.LinkedPlayerId != null && ids.Contains(e.LinkedPlayerId.Value) && b.RemovedAt == null
            select e.LinkedPlayerId!.Value).ToListAsync(ct);
        return banned.ToHashSet();
    }
}

internal sealed class PlayerDirectory(IPlayerStatusQuery players) : IPlayerDirectory
{
    public async Task<bool> Exists(TenantId tenantId, Guid playerId, CancellationToken ct) => await players.GetStatus(tenantId, playerId, ct) is not null;
}
